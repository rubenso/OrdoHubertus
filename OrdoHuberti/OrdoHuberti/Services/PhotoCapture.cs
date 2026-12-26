using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Services;

/// <summary>Fotoaparát a GPS telefonu. Snímek se zmenší na 1600 px, aby se rychle ukládal a nahrával i při slabém signálu v honitbě.</summary>
public sealed class PhotoCapture : IPhotoCapture
{
    private const float MaxSide = 1600;

    public async Task<CapturedPhoto?> CaptureAsync()
    {
        if (!MediaPicker.Default.IsCaptureSupported) throw new InvalidOperationException("Toto zařízení nemá fotoaparát.");
        if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
            throw new InvalidOperationException("Aplikace nemá povolený fotoaparát. Povolte ho v nastavení telefonu.");

        // Poloha se začne zjišťovat ještě před otevřením fotoaparátu, aby byla k dispozici hned po vyfocení.
        var location = StartLocation();

        var file = await MediaPicker.Default.CapturePhotoAsync();
        if (file is null) return null;
        var takenAt = DateTime.UtcNow;

        await using var source = await file.OpenReadAsync();
        var data = Shrink(source);
        if (data.Length > HarvestPhoto.MaxBytes) throw new InvalidOperationException("Snímek je příliš velký.");

        var where = await location;
        return new CapturedPhoto(data, "image/jpeg", takenAt, where?.Latitude, where?.Longitude);
    }

    private static byte[] Shrink(Stream source)
    {
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        buffer.Position = 0;
        try
        {
            using var image = PlatformImage.FromStream(buffer);
            using var small = image.Width > MaxSide || image.Height > MaxSide ? image.Downsize(MaxSide, true) : image;
            return small.AsBytes(ImageFormat.Jpeg, 0.8f);
        }
        catch (Exception) when (buffer.Length <= HarvestPhoto.MaxBytes)
        {
            // Zmenšení se nepovedlo: ponechá se původní snímek, pokud není příliš velký.
            return buffer.ToArray();
        }
    }

    private static async Task<Location?> StartLocation()
    {
        try
        {
            if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted) return null;
            try
            {
                return await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(10)));
            }
            catch (Exception)
            {
                return await Geolocation.Default.GetLastKnownLocationAsync();
            }
        }
        catch (Exception)
        {
            // Bez polohy se fotografie uloží také; souřadnice lze doplnit ručně.
            return null;
        }
    }
}

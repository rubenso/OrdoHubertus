// Poloha zařízení pro formuláře. Vrací objekt místo výjimky, aby chyba nerozbila obvod Blazoru.
export function getPosition() {
    return new Promise(resolve => {
        if (!navigator.geolocation) {
            resolve({ error: "unsupported" });
            return;
        }
        navigator.geolocation.getCurrentPosition(
            p => resolve({ lat: p.coords.latitude, lon: p.coords.longitude, accuracy: p.coords.accuracy }),
            e => resolve({ error: e.code === 1 ? "denied" : "unavailable" }),
            { enableHighAccuracy: true, timeout: 15000, maximumAge: 0 });
    });
}

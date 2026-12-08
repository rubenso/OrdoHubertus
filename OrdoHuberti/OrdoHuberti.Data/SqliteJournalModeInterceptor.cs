using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace OrdoHuberti.Data;

/// <summary>
/// Nastaví režim žurnálu SQLite při otevření spojení. Na síťových discích (Azure App Service /home)
/// je režim WAL nespolehlivý, proto se tam používá DELETE.
/// </summary>
public sealed class SqliteJournalModeInterceptor : DbConnectionInterceptor
{
    private readonly string _command;

    public SqliteJournalModeInterceptor(string mode)
    {
        var normalized = mode.Trim().ToUpperInvariant();
        if (normalized is not ("WAL" or "DELETE" or "TRUNCATE" or "PERSIST"))
        {
            throw new ArgumentException("Nepodporovaný režim žurnálu SQLite: " + mode, nameof(mode));
        }
        _command = "PRAGMA journal_mode=" + normalized + ";";
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Apply(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Apply(connection);
        return Task.CompletedTask;
    }

    private void Apply(DbConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = _command;
        cmd.ExecuteNonQuery();
    }
}

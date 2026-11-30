using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace OrdoHuberti.Data;

/// <summary>Záloha a obnova souboru SQLite pomocí zálohovacího API SQLite (bezpečné i za provozu).</summary>
public static class SqliteBackup
{
    private static string Conn(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();

    /// <summary>Vytvoří konzistentní kopii databáze do jednoho souboru.</summary>
    public static void CopyTo(string sourcePath, string destinationPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(destinationPath)) File.Delete(destinationPath);

        using (var src = new SqliteConnection(Conn(sourcePath, SqliteOpenMode.ReadOnly)))
        using (var dst = new SqliteConnection(Conn(destinationPath)))
        {
            src.Open();
            dst.Open();
            src.BackupDatabase(dst);
        }

        SqliteConnection.ClearAllPools();
    }

    /// <summary>Zkontroluje, že soubor je platná záloha této aplikace. Vrací popis chyby, nebo null.</summary>
    public static string? Validate(string backupPath)
    {
        if (!File.Exists(backupPath)) return "Soubor zálohy neexistuje.";
        try
        {
            using var con = new SqliteConnection(Conn(backupPath, SqliteOpenMode.ReadOnly));
            con.Open();

            if (Scalar(con, "PRAGMA integrity_check") != "ok") return "Soubor je poškozený.";
            if (Scalar(con, "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('Members','Tenants','__EFMigrationsHistory')") != "3")
                return "Soubor není záloha aplikace OrdoHuberti.";

            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory";
            var known = KnownMigrations();
            using var r = cmd.ExecuteReader();
            while (r.Read())
                if (!known.Contains(r.GetString(0)))
                    return "Záloha pochází z novější verze aplikace. Nejdřív aplikaci aktualizujte.";
            return null;
        }
        catch (SqliteException)
        {
            return "Soubor není platná databáze.";
        }
        finally
        {
            SqliteConnection.ClearAllPools();
        }
    }

    /// <summary>
    /// Nahradí obsah databáze zálohou. Před obnovou uloží kopii původních dat (soubor s příponou .before-restore).
    /// Aplikace se po obnově musí restartovat. Vrací popis chyby, nebo null.
    /// </summary>
    public static string? Restore(string backupPath, string databasePath)
    {
        var error = Validate(backupPath);
        if (error is not null) return error;

        SqliteConnection.ClearAllPools();
        try
        {
            if (File.Exists(databasePath)) CopyTo(databasePath, databasePath + ".before-restore");

            using var src = new SqliteConnection(Conn(backupPath, SqliteOpenMode.ReadOnly));
            using var dst = new SqliteConnection(Conn(databasePath));
            src.Open();
            dst.Open();
            src.BackupDatabase(dst);
            return null;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return "Obnovu se nepodařilo dokončit: " + ex.Message;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
        }
    }

    private static string? Scalar(SqliteConnection con, string sql)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar());
    }

    private static HashSet<string> KnownMigrations()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        return db.Database.GetMigrations().ToHashSet();
    }
}

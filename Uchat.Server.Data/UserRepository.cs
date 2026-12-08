using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
namespace Uchat.Server.Data;

public sealed class UserRepository(Database db)
{
    private const int Iterations = 100_000;

    public long? Register(string username, string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Hash(password, salt);
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO users (username, password_hash, salt, created_at)
            VALUES ($u, $h, $s, $t) RETURNING id;
            """;
        cmd.Parameters.AddWithValue("$u", username);
        cmd.Parameters.AddWithValue("$h", hash);
        cmd.Parameters.AddWithValue("$s", salt);
        cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        try { return (long)cmd.ExecuteScalar()!; }
        catch (SqliteException e) when (e.SqliteErrorCode == 19) { return null; }
    }

    public long? Login(string username, string password)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, password_hash, salt FROM users WHERE username = $u;";
        cmd.Parameters.AddWithValue("$u", username);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        byte[] stored = (byte[])r["password_hash"];
        byte[] salt = (byte[])r["salt"];
        return CryptographicOperations.FixedTimeEquals(stored, Hash(password, salt))
            ? r.GetInt64(0) : null;
    }

    private static byte[] Hash(string pw, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pw, salt, Iterations, HashAlgorithmName.SHA256, 32);
}
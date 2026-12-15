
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
            VALUES ($u, $h, $s, $t)
            RETURNING id;
            """;

        cmd.Parameters.AddWithValue("$u", username);
        cmd.Parameters.AddWithValue("$h", hash);
        cmd.Parameters.AddWithValue("$s", salt);
        cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        try
        {
            return (long)cmd.ExecuteScalar()!;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            return null;
        }
    }

    public long? Login(string username, string password)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT id, password_hash, salt
            FROM users
            WHERE username = $u;
            """;

        cmd.Parameters.AddWithValue("$u", username);

        using var reader = cmd.ExecuteReader();

        if (!reader.Read())
            return null;

        byte[] stored = (byte[])reader["password_hash"];
        byte[] salt = (byte[])reader["salt"];

        return CryptographicOperations.FixedTimeEquals(
            stored,
            Hash(password, salt))
            ? reader.GetInt64(0)
            : null;
    }

    public List<UserSummaryDto> SearchUsers(
        string query,
        long currentUserId)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT id, username
            FROM users
            WHERE username LIKE $query ESCAPE '\'
              AND id != $currentUserId
            ORDER BY username
            LIMIT 50;
            """;

        string escapedQuery = query
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");

        cmd.Parameters.AddWithValue("$query", $"%{escapedQuery}%");
        cmd.Parameters.AddWithValue("$currentUserId", currentUserId);

        using var reader = cmd.ExecuteReader();

        var users = new List<UserSummaryDto>();

        while (reader.Read())
        {
            users.Add(new UserSummaryDto(
                reader.GetInt64(0),
                reader.GetString(1)));
        }

        return users;
    }

    private static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            32);
}

public sealed record UserSummaryDto(long UserId, string Username);

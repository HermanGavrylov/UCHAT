using Microsoft.Data.Sqlite;

namespace Uchat.Server.Data;

public sealed class GroupRepository(Database db)
{
    public const int MaxTitleLength = 64;
    public const int MaxMembers = 50;

    public long Create(long creatorId, string title, IEnumerable<long> memberIds)
    {
        title = title.Trim();

        if (title.Length == 0 || title.Length > MaxTitleLength)
            throw new ArgumentException("Bad group title.");

        var members = memberIds
            .Append(creatorId)
            .Distinct()
            .ToList();

        if (members.Count < 2 || members.Count > MaxMembers)
            throw new ArgumentException("Bad member count.");

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        EnsureUsersExist(conn, transaction, members);

        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long conversationId;

        using (var create = conn.CreateCommand())
        {
            create.Transaction = transaction;
            create.CommandText = """
                INSERT INTO conversations (created_at)
                VALUES ($createdAt)
                RETURNING id;
                """;
            create.Parameters.AddWithValue("$createdAt", createdAt);

            conversationId = Convert.ToInt64(create.ExecuteScalar());
        }

        using (var group = conn.CreateCommand())
        {
            group.Transaction = transaction;
            group.CommandText = """
                INSERT INTO group_conversations
                    (conversation_id, title, created_by)
                VALUES
                    ($conversationId, $title, $createdBy);
                """;
            group.Parameters.AddWithValue("$conversationId", conversationId);
            group.Parameters.AddWithValue("$title", title);
            group.Parameters.AddWithValue("$createdBy", creatorId);

            group.ExecuteNonQuery();
        }

        InsertMembers(conn, transaction, conversationId, members);

        transaction.Commit();

        return conversationId;
    }
    public List<long> AddMembers(
        long conversationId,
        long actorId,
        IEnumerable<long> userIds)
    {
        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        if (GetTitle(conn, transaction, conversationId) is null)
            throw new KeyNotFoundException("Not a group.");

        var current = GetMemberIds(conn, transaction, conversationId);

        if (!current.Contains(actorId))
            throw new UnauthorizedAccessException();

        var added = userIds
            .Distinct()
            .Where(id => !current.Contains(id))
            .ToList();

        if (current.Count + added.Count > MaxMembers)
            throw new ArgumentException("Too many members.");

        EnsureUsersExist(conn, transaction, added);
        InsertMembers(conn, transaction, conversationId, added);

        transaction.Commit();

        return added;
    }
    public List<UserSummaryDto> GetMembers(long conversationId, long requesterId)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT u.id, u.username
            FROM conversation_members m
            INNER JOIN users u ON u.id = m.user_id
            WHERE m.conversation_id = $conversationId
            ORDER BY u.username;
            """;
        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        var members = new List<UserSummaryDto>();

        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                members.Add(new UserSummaryDto(
                    reader.GetInt64(0),
                    reader.GetString(1)));
            }
        }

        if (!members.Any(m => m.UserId == requesterId))
            throw new UnauthorizedAccessException();

        return members;
    }

    public string? GetTitle(long conversationId)
    {
        using var conn = db.Open();
        return GetTitle(conn, null, conversationId);
    }

    private static string? GetTitle(
        SqliteConnection conn,
        SqliteTransaction? transaction,
        long conversationId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            SELECT title
            FROM group_conversations
            WHERE conversation_id = $conversationId;
            """;
        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        return cmd.ExecuteScalar() as string;
    }

    private static HashSet<long> GetMemberIds(
        SqliteConnection conn,
        SqliteTransaction transaction,
        long conversationId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            SELECT user_id
            FROM conversation_members
            WHERE conversation_id = $conversationId;
            """;
        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        using var reader = cmd.ExecuteReader();
        var ids = new HashSet<long>();

        while (reader.Read())
            ids.Add(reader.GetInt64(0));

        return ids;
    }

    private static void EnsureUsersExist(
        SqliteConnection conn,
        SqliteTransaction transaction,
        IEnumerable<long> userIds)
    {
        foreach (long userId in userIds)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT 1 FROM users WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", userId);

            if (cmd.ExecuteScalar() is null)
                throw new KeyNotFoundException($"User {userId} not found.");
        }
    }

    private static void InsertMembers(
        SqliteConnection conn,
        SqliteTransaction transaction,
        long conversationId,
        IEnumerable<long> userIds)
    {
        foreach (long userId in userIds)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT OR IGNORE INTO conversation_members
                    (conversation_id, user_id)
                VALUES
                    ($conversationId, $userId);
                """;
            cmd.Parameters.AddWithValue("$conversationId", conversationId);
            cmd.Parameters.AddWithValue("$userId", userId);

            cmd.ExecuteNonQuery();
        }
    }
}
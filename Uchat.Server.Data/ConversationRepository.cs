
using Microsoft.Data.Sqlite;

namespace Uchat.Server.Data;

public sealed class ConversationRepository(Database db)
{
    public List<long> GetMemberIds(long conversationId)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT user_id
            FROM conversation_members
            WHERE conversation_id = $conversationId;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        using var reader = cmd.ExecuteReader();

        var members = new List<long>();

        while (reader.Read())
            members.Add(reader.GetInt64(0));

        return members;
    }

    public long GetOrCreateDirect(long firstUserId, long secondUserId)
    {
        if (firstUserId == secondUserId)
            throw new ArgumentException(
                "A conversation requires two different users.");

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        using (var find = conn.CreateCommand())
        {
            find.Transaction = transaction;

            find.CommandText = """
                SELECT c.id
                FROM conversations c
                WHERE EXISTS (
                    SELECT 1 FROM conversation_members
                    WHERE conversation_id = c.id AND user_id = $first
                )
                AND EXISTS (
                    SELECT 1 FROM conversation_members
                    WHERE conversation_id = c.id AND user_id = $second
                )
                AND (
                    SELECT COUNT(*) FROM conversation_members
                    WHERE conversation_id = c.id
                ) = 2
                AND NOT EXISTS (
                    SELECT 1 FROM group_conversations g
                    WHERE g.conversation_id = c.id
                )
                LIMIT 1;
                """;

            find.Parameters.AddWithValue("$first", firstUserId);
            find.Parameters.AddWithValue("$second", secondUserId);

            var existing = find.ExecuteScalar();

            if (existing is not null)
            {
                transaction.Commit();
                return Convert.ToInt64(existing);
            }
        }

        long conversationId;

        using (var create = conn.CreateCommand())
        {
            create.Transaction = transaction;

            create.CommandText = """
                INSERT INTO conversations (created_at)
                VALUES ($createdAt)
                RETURNING id;
                """;

            create.Parameters.AddWithValue(
                "$createdAt",
                DateTimeOffset.UtcNow.ToUnixTimeSeconds());

            conversationId = Convert.ToInt64(create.ExecuteScalar());
        }

        using (var addMembers = conn.CreateCommand())
        {
            addMembers.Transaction = transaction;

            addMembers.CommandText = """
                INSERT INTO conversation_members (conversation_id, user_id)
                VALUES ($conversationId, $first),
                       ($conversationId, $second);
                """;

            addMembers.Parameters.AddWithValue("$conversationId", conversationId);
            addMembers.Parameters.AddWithValue("$first", firstUserId);
            addMembers.Parameters.AddWithValue("$second", secondUserId);

            addMembers.ExecuteNonQuery();
        }

        transaction.Commit();

        return conversationId;
    }

    // Moves the user's read marker to the newest message in the chat.
    // Returns false when the user is not a member of that chat.
    public bool MarkRead(long conversationId, long userId)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            UPDATE conversation_members
            SET last_read_message_id = MAX(
                last_read_message_id,
                COALESCE((
                    SELECT MAX(id)
                    FROM messages
                    WHERE conversation_id = $conversationId
                ), 0))
            WHERE conversation_id = $conversationId
              AND user_id = $userId;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$userId", userId);

        return cmd.ExecuteNonQuery() > 0;
    }

    public List<ConversationSummaryDto> ListConversations(long userId)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT
                c.id,
                other.username,
                0 AS is_group,
                (
                    SELECT COUNT(*)
                    FROM messages m
                    WHERE m.conversation_id = c.id
                      AND m.id > mine.last_read_message_id
                      AND m.sender_id != $userId
                      AND m.deleted = 0
                ) AS unread_count
            FROM conversations c
            INNER JOIN conversation_members mine
                ON mine.conversation_id = c.id
                AND mine.user_id = $userId
            INNER JOIN conversation_members other_member
                ON other_member.conversation_id = c.id
                AND other_member.user_id != $userId
            INNER JOIN users other
                ON other.id = other_member.user_id
            WHERE (
                SELECT COUNT(*)
                FROM conversation_members cm
                WHERE cm.conversation_id = c.id
            ) = 2
            AND NOT EXISTS (
                SELECT 1 FROM group_conversations g
                WHERE g.conversation_id = c.id
            )

            UNION ALL

            SELECT
                g.conversation_id,
                g.title,
                1 AS is_group,
                (
                    SELECT COUNT(*)
                    FROM messages m
                    WHERE m.conversation_id = g.conversation_id
                      AND m.id > mine.last_read_message_id
                      AND m.sender_id != $userId
                      AND m.deleted = 0
                ) AS unread_count
            FROM group_conversations g
            INNER JOIN conversation_members mine
                ON mine.conversation_id = g.conversation_id
                AND mine.user_id = $userId

            ORDER BY 1 DESC;
            """;

        cmd.Parameters.AddWithValue("$userId", userId);

        using var reader = cmd.ExecuteReader();

        var conversations = new List<ConversationSummaryDto>();

        while (reader.Read())
        {
            conversations.Add(new ConversationSummaryDto(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2) == 1,
                reader.GetInt32(3)));
        }

        return conversations;
    }
}

public sealed record ConversationSummaryDto(
    long ConversationId,
    string Title,
    bool IsGroup = false,
    int UnreadCount = 0);
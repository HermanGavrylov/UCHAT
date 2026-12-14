
using Microsoft.Data.Sqlite;

namespace Uchat.Server.Data;

public sealed record MessageRecord(
    long Id,
    long Sequence,
    long ConversationId,
    long SenderId,
    string Text,
    long CreatedAt
);

public sealed class MessageRepository(Database db)
{
    public MessageRecord SaveMessage(
        long conversationId,
        long senderId,
        string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Message cannot be empty.");

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        using (var check = conn.CreateCommand())
        {
            check.Transaction = transaction;
            check.CommandText = """
                SELECT COUNT(*)
                FROM conversation_members
                WHERE conversation_id = $conversationId
                  AND user_id = $senderId;
                """;

            check.Parameters.AddWithValue("$conversationId", conversationId);
            check.Parameters.AddWithValue("$senderId", senderId);

            if (Convert.ToInt64(check.ExecuteScalar()) == 0)
                throw new UnauthorizedAccessException(
                    "User is not a member of this conversation.");
        }

        long sequence;

        using (var getSequence = conn.CreateCommand())
        {
            getSequence.Transaction = transaction;
            getSequence.CommandText = """
                SELECT COALESCE(MAX(seq), 0) + 1
                FROM messages
                WHERE conversation_id = $conversationId;
                """;

            getSequence.Parameters.AddWithValue("$conversationId", conversationId);
            sequence = Convert.ToInt64(getSequence.ExecuteScalar());
        }

        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long messageId;

        using (var insert = conn.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO messages
                    (seq, conversation_id, sender_id, text, created_at)
                VALUES
                    ($seq, $conversationId, $senderId, $text, $createdAt)
                RETURNING id;
                """;

            insert.Parameters.AddWithValue("$seq", sequence);
            insert.Parameters.AddWithValue("$conversationId", conversationId);
            insert.Parameters.AddWithValue("$senderId", senderId);
            insert.Parameters.AddWithValue("$text", text.Trim());
            insert.Parameters.AddWithValue("$createdAt", createdAt);

            messageId = Convert.ToInt64(insert.ExecuteScalar());
        }

        transaction.Commit();

        return new MessageRecord(
            messageId,
            sequence,
            conversationId,
            senderId,
            text.Trim(),
            createdAt);
    }

    public List<MessageRecord> GetHistory(
        long conversationId,
        long userId,
        long afterSequence)
    {
        using var conn = db.Open();

        using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT COUNT(*)
                FROM conversation_members
                WHERE conversation_id = $conversationId
                  AND user_id = $userId;
                """;

            check.Parameters.AddWithValue("$conversationId", conversationId);
            check.Parameters.AddWithValue("$userId", userId);

            if (Convert.ToInt64(check.ExecuteScalar()) == 0)
                throw new UnauthorizedAccessException(
                    "User is not a member of this conversation.");
        }

        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT id, seq, conversation_id, sender_id, text, created_at
            FROM messages
            WHERE conversation_id = $conversationId
              AND seq > $afterSequence
            ORDER BY seq ASC;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$afterSequence", afterSequence);

        using var reader = cmd.ExecuteReader();

        var messages = new List<MessageRecord>();

        while (reader.Read())
        {
            messages.Add(new MessageRecord(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.GetString(4),
                reader.GetInt64(5)));
        }

        return messages;
    }
}

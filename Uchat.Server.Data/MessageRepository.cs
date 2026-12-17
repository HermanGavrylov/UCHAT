
namespace Uchat.Server.Data;

public sealed record MessageRecord(
    long Id,
    long Sequence,
    long ConversationId,
    long SenderId,
    string Text,
    long CreatedAt
);

public sealed record MessageChangeRecord(
    long Id,
    long Sequence,
    long ConversationId,
    long MessageId,
    string ChangeType,
    long ActorId,
    string? Text,
    long CreatedAt
);

public sealed class MessageRepository(Database db)
{
    private static readonly HashSet<string> AllowedReactions =
    [
        "👍", "❤️", "😂", "😮", "😢", "🔥"
    ];

    public MessageRecord SaveMessage(
        long conversationId,
        long senderId,
        string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Message cannot be empty.");

        text = text.Trim();

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        EnsureMember(conn, transaction, conversationId, senderId);

        long sequence = GetNextSequence(conn, transaction, conversationId);
        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        long messageId;

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO messages
                    (seq, conversation_id, sender_id, text, created_at)
                VALUES
                    ($seq, $conversationId, $senderId, $text, $createdAt)
                RETURNING id;
                """;

            cmd.Parameters.AddWithValue("$seq", sequence);
            cmd.Parameters.AddWithValue("$conversationId", conversationId);
            cmd.Parameters.AddWithValue("$senderId", senderId);
            cmd.Parameters.AddWithValue("$text", text);
            cmd.Parameters.AddWithValue("$createdAt", createdAt);

            messageId = Convert.ToInt64(cmd.ExecuteScalar());
        }

        InsertChange(
            conn,
            transaction,
            sequence,
            conversationId,
            messageId,
            "create",
            senderId,
            text,
            createdAt);

        transaction.Commit();

        return new MessageRecord(
            messageId,
            sequence,
            conversationId,
            senderId,
            text,
            createdAt);
    }

    public MessageChangeRecord EditMessage(
        long conversationId,
        long messageId,
        long userId,
        string newText)
    {
        if (string.IsNullOrWhiteSpace(newText))
            throw new ArgumentException("Message cannot be empty.");

        newText = newText.Trim();

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        EnsureMember(conn, transaction, conversationId, userId);

        EnsureAuthor(
            conn,
            transaction,
            conversationId,
            messageId,
            userId);

        long sequence = GetNextSequence(conn, transaction, conversationId);
        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE messages
                SET text = $text,
                    edited_at = $editedAt
                WHERE id = $messageId
                  AND conversation_id = $conversationId;
                """;

            cmd.Parameters.AddWithValue("$text", newText);
            cmd.Parameters.AddWithValue("$editedAt", createdAt);
            cmd.Parameters.AddWithValue("$messageId", messageId);
            cmd.Parameters.AddWithValue("$conversationId", conversationId);

            cmd.ExecuteNonQuery();
        }

        var change = InsertChange(
            conn,
            transaction,
            sequence,
            conversationId,
            messageId,
            "edit",
            userId,
            newText,
            createdAt);

        transaction.Commit();

        return change;
    }

    public MessageChangeRecord DeleteMessage(
        long conversationId,
        long messageId,
        long userId)
    {
        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        EnsureMember(conn, transaction, conversationId, userId);

        EnsureAuthor(
            conn,
            transaction,
            conversationId,
            messageId,
            userId);

        long sequence = GetNextSequence(conn, transaction, conversationId);
        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE messages
                SET deleted = 1
                WHERE id = $messageId
                  AND conversation_id = $conversationId;
                """;

            cmd.Parameters.AddWithValue("$messageId", messageId);
            cmd.Parameters.AddWithValue("$conversationId", conversationId);

            cmd.ExecuteNonQuery();
        }

        var change = InsertChange(
            conn,
            transaction,
            sequence,
            conversationId,
            messageId,
            "delete",
            userId,
            null,
            createdAt);

        transaction.Commit();

        return change;
    }

    public MessageChangeRecord SetReaction(
        long conversationId,
        long messageId,
        long userId,
        string emoji)
    {
        if (!AllowedReactions.Contains(emoji))
            throw new ArgumentException("Unsupported reaction.");

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();

        EnsureMember(conn, transaction, conversationId, userId);
        EnsureMessageCanBeReactedTo(
            conn,
            transaction,
            conversationId,
            messageId);

        string? currentEmoji;

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                SELECT emoji
                FROM message_reactions
                WHERE message_id = $messageId
                  AND user_id = $userId;
                """;

            cmd.Parameters.AddWithValue("$messageId", messageId);
            cmd.Parameters.AddWithValue("$userId", userId);

            currentEmoji = cmd.ExecuteScalar() as string;
        }

        string? newEmoji = currentEmoji == emoji ? null : emoji;

        if (newEmoji is null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                DELETE FROM message_reactions
                WHERE message_id = $messageId
                  AND user_id = $userId;
                """;

            cmd.Parameters.AddWithValue("$messageId", messageId);
            cmd.Parameters.AddWithValue("$userId", userId);
            cmd.ExecuteNonQuery();
        }
        else
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO message_reactions (
                    message_id,
                    user_id,
                    emoji,
                    created_at
                )
                VALUES (
                    $messageId,
                    $userId,
                    $emoji,
                    $createdAt
                )
                ON CONFLICT(message_id, user_id)
                DO UPDATE SET
                    emoji = excluded.emoji,
                    created_at = excluded.created_at;
                """;

            cmd.Parameters.AddWithValue("$messageId", messageId);
            cmd.Parameters.AddWithValue("$userId", userId);
            cmd.Parameters.AddWithValue("$emoji", newEmoji);
            cmd.Parameters.AddWithValue(
                "$createdAt",
                DateTimeOffset.UtcNow.ToUnixTimeSeconds());

            cmd.ExecuteNonQuery();
        }

        long sequence = GetNextSequence(
            conn,
            transaction,
            conversationId);

        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var change = InsertChange(
            conn,
            transaction,
            sequence,
            conversationId,
            messageId,
            "reaction",
            userId,
            newEmoji,
            createdAt);

        transaction.Commit();

        return change;
    }

    public List<MessageChangeRecord> GetHistory(
        long conversationId,
        long userId,
        long afterSequence)
    {
        if (afterSequence < 0)
            throw new ArgumentException("Sequence cannot be negative.");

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
            SELECT
                id,
                seq,
                conversation_id,
                message_id,
                change_type,
                actor_id,
                text,
                created_at
            FROM message_changes
            WHERE conversation_id = $conversationId
              AND seq > $afterSequence
            ORDER BY seq ASC;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$afterSequence", afterSequence);

        using var reader = cmd.ExecuteReader();

        var changes = new List<MessageChangeRecord>();

        while (reader.Read())
        {
            changes.Add(new MessageChangeRecord(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.GetString(4),
                reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetInt64(7)));
        }

        return changes;
    }

    private static void EnsureMember(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long conversationId,
        long userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;

        cmd.CommandText = """
            SELECT COUNT(*)
            FROM conversation_members
            WHERE conversation_id = $conversationId
              AND user_id = $userId;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$userId", userId);

        if (Convert.ToInt64(cmd.ExecuteScalar()) == 0)
            throw new UnauthorizedAccessException(
                "User is not a member of this conversation.");
    }

    private static void EnsureAuthor(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long conversationId,
        long messageId,
        long userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;

        cmd.CommandText = """
            SELECT sender_id, deleted
            FROM messages
            WHERE id = $messageId
              AND conversation_id = $conversationId;
            """;

        cmd.Parameters.AddWithValue("$messageId", messageId);
        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        using var reader = cmd.ExecuteReader();

        if (!reader.Read())
            throw new KeyNotFoundException("Message not found.");

        long senderId = reader.GetInt64(0);
        bool deleted = reader.GetInt64(1) != 0;

        if (senderId != userId)
            throw new UnauthorizedAccessException(
                "Only the message author can modify this message.");

        if (deleted)
            throw new InvalidOperationException(
                "Message has already been deleted.");
    }

    private static void EnsureMessageCanBeReactedTo(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long conversationId,
        long messageId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;

        cmd.CommandText = """
            SELECT deleted
            FROM messages
            WHERE id = $messageId
              AND conversation_id = $conversationId;
            """;

        cmd.Parameters.AddWithValue("$messageId", messageId);
        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        object? result = cmd.ExecuteScalar();

        if (result is null)
            throw new KeyNotFoundException("Message not found.");

        if (Convert.ToInt64(result) != 0)
            throw new InvalidOperationException(
                "Cannot react to a deleted message.");
    }

    private static long GetNextSequence(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long conversationId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;

        cmd.CommandText = """
            SELECT COALESCE(MAX(seq), 0) + 1
            FROM message_changes
            WHERE conversation_id = $conversationId;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);

        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static MessageChangeRecord InsertChange(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        long sequence,
        long conversationId,
        long messageId,
        string changeType,
        long actorId,
        string? text,
        long createdAt)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;

        cmd.CommandText = """
            INSERT INTO message_changes
                (seq, conversation_id, message_id, change_type,
                 actor_id, text, created_at)
            VALUES
                ($seq, $conversationId, $messageId, $changeType,
                 $actorId, $text, $createdAt)
            RETURNING id;
            """;

        cmd.Parameters.AddWithValue("$seq", sequence);
        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$messageId", messageId);
        cmd.Parameters.AddWithValue("$changeType", changeType);
        cmd.Parameters.AddWithValue("$actorId", actorId);
        cmd.Parameters.AddWithValue("$text", (object?)text ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$createdAt", createdAt);

        long id = Convert.ToInt64(cmd.ExecuteScalar());

        return new MessageChangeRecord(
            id,
            sequence,
            conversationId,
            messageId,
            changeType,
            actorId,
            text,
            createdAt);
    }
}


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
            throw new ArgumentException("A conversation requires two different users.");

        using var conn = db.Open();
        using var transaction = conn.BeginTransaction();



        using (var find = conn.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = """
                SELECT c.id
                FROM conversations c
                WHERE
                    EXISTS (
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
                VALUES ($conversationId, $first), ($conversationId, $second);
                """;

            addMembers.Parameters.AddWithValue("$conversationId", conversationId);
            addMembers.Parameters.AddWithValue("$first", firstUserId);
            addMembers.Parameters.AddWithValue("$second", secondUserId);

            addMembers.ExecuteNonQuery();
        }

        transaction.Commit();
        return conversationId;
    }
}


using Microsoft.Data.Sqlite;

namespace Uchat.Server.Data;

public sealed record FileRecord(
    long Id,
    long ConversationId,
    long SenderId,
    string FileName,
    string StorageName,
    string ContentType,
    long Size,
    string Sha256,
    long CreatedAt
);

public sealed class FileRepository(Database db)
{
    public FileRecord Save(
        long conversationId,
        long senderId,
        string fileName,
        string storageName,
        string contentType,
        long size,
        string sha256)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        cmd.CommandText = """
            INSERT INTO files (
                conversation_id,
                sender_id,
                file_name,
                storage_name,
                content_type,
                size,
                sha256,
                created_at
            )
            VALUES (
                $conversationId,
                $senderId,
                $fileName,
                $storageName,
                $contentType,
                $size,
                $sha256,
                $createdAt
            )
            RETURNING id;
            """;

        cmd.Parameters.AddWithValue("$conversationId", conversationId);
        cmd.Parameters.AddWithValue("$senderId", senderId);
        cmd.Parameters.AddWithValue("$fileName", fileName);
        cmd.Parameters.AddWithValue("$storageName", storageName);
        cmd.Parameters.AddWithValue("$contentType", contentType);
        cmd.Parameters.AddWithValue("$size", size);
        cmd.Parameters.AddWithValue("$sha256", sha256);
        cmd.Parameters.AddWithValue("$createdAt", createdAt);

        long id = Convert.ToInt64(cmd.ExecuteScalar());

        return new FileRecord(
            id,
            conversationId,
            senderId,
            fileName,
            storageName,
            contentType,
            size,
            sha256,
            createdAt);
    }

    public FileRecord? GetById(long fileId)
    {
        using var conn = db.Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT
                id,
                conversation_id,
                sender_id,
                file_name,
                storage_name,
                content_type,
                size,
                sha256,
                created_at
            FROM files
            WHERE id = $id;
            """;

        cmd.Parameters.AddWithValue("$id", fileId);

        using var reader = cmd.ExecuteReader();

        if (!reader.Read())
            return null;

        return new FileRecord(
            reader.GetInt64(0),
            reader.GetInt64(1),
            reader.GetInt64(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetInt64(6),
            reader.GetString(7),
            reader.GetInt64(8));
    }
}


using Microsoft.Data.Sqlite;

namespace Uchat.Server.Data;

public sealed class Database
{
    private readonly string _connString;

    public Database(string path)
    {
        _connString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        }.ToString();
    }

    public SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connString);
        conn.Open();
        return conn;
    }

    public void EnsureCreated()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA foreign_keys=ON;

            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL UNIQUE COLLATE NOCASE,
                password_hash BLOB NOT NULL,
                salt BLOB NOT NULL,
                created_at INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS conversations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                created_at INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS conversation_members (
                conversation_id INTEGER NOT NULL REFERENCES conversations(id),
                user_id INTEGER NOT NULL REFERENCES users(id),
                PRIMARY KEY (conversation_id, user_id)
            );

            CREATE TABLE IF NOT EXISTS messages (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                seq INTEGER NOT NULL,
                conversation_id INTEGER NOT NULL REFERENCES conversations(id),
                sender_id INTEGER NOT NULL REFERENCES users(id),
                text TEXT NOT NULL,
                created_at INTEGER NOT NULL,
                edited_at INTEGER,
                deleted INTEGER NOT NULL DEFAULT 0,
                UNIQUE(conversation_id, seq)
            );

            CREATE TABLE IF NOT EXISTS message_changes (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                seq INTEGER NOT NULL,
                conversation_id INTEGER NOT NULL REFERENCES conversations(id),
                message_id INTEGER NOT NULL REFERENCES messages(id),
                change_type TEXT NOT NULL
                    CHECK (change_type IN ('create', 'edit', 'delete')),
                actor_id INTEGER NOT NULL REFERENCES users(id),
                text TEXT,
                created_at INTEGER NOT NULL,
                UNIQUE(conversation_id, seq)
            );

            CREATE INDEX IF NOT EXISTS idx_message_changes_history
            ON message_changes(conversation_id, seq);

            INSERT OR IGNORE INTO message_changes (
                seq,
                conversation_id,
                message_id,
                change_type,
                actor_id,
                text,
                created_at
            )
            SELECT
                seq,
                conversation_id,
                id,
                'create',
                sender_id,
                text,
                created_at
            FROM messages;

            CREATE TABLE IF NOT EXISTS files (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                conversation_id INTEGER NOT NULL
                    REFERENCES conversations(id),
                sender_id INTEGER NOT NULL REFERENCES users(id),
                file_name TEXT NOT NULL,
                storage_name TEXT NOT NULL UNIQUE,
                content_type TEXT NOT NULL,
                size INTEGER NOT NULL CHECK(size >= 0),
                sha256 TEXT NOT NULL,
                created_at INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_files_conversation
            ON files(conversation_id, created_at);

            CREATE TABLE IF NOT EXISTS group_conversations (
                conversation_id INTEGER PRIMARY KEY
                    REFERENCES conversations(id),
                title TEXT NOT NULL,
                created_by INTEGER NOT NULL REFERENCES users(id)
            );
            """;

        cmd.ExecuteNonQuery();
    }
}
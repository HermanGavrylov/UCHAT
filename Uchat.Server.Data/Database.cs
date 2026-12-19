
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
                created_at INTEGER NOT NULL,
                theme TEXT
            );

            CREATE TABLE IF NOT EXISTS conversations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                created_at INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS conversation_members (
                conversation_id INTEGER NOT NULL REFERENCES conversations(id),
                user_id INTEGER NOT NULL REFERENCES users(id),
                last_read_message_id INTEGER NOT NULL DEFAULT 0,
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
                    CHECK (change_type IN ('create', 'edit', 'delete', 'reaction')),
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

            CREATE TABLE IF NOT EXISTS message_reactions (
                message_id INTEGER NOT NULL REFERENCES messages(id) ON DELETE CASCADE,
                user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                emoji TEXT NOT NULL CHECK (
                    emoji IN ('👍', '❤️', '😂', '😮', '😢', '🔥')
                ),
                created_at INTEGER NOT NULL,
                PRIMARY KEY (message_id, user_id)
            );

            CREATE INDEX IF NOT EXISTS idx_message_reactions_message
            ON message_reactions(message_id);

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

        MigrateMessageChanges(conn);
        MigrateUserTheme(conn);
        MigrateLastRead(conn);
    }

    // Older databases have no read marker. Add it and mark everything already
    // there as read, so an upgrade does not light up every chat at once.
    private static void MigrateLastRead(SqliteConnection conn)
    {
        using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT COUNT(*)
                FROM pragma_table_info('conversation_members')
                WHERE name = 'last_read_message_id';
                """;

            if ((long)check.ExecuteScalar()! > 0)
                return;
        }

        using var alter = conn.CreateCommand();
        alter.CommandText = """
            ALTER TABLE conversation_members
            ADD COLUMN last_read_message_id INTEGER NOT NULL DEFAULT 0;

            UPDATE conversation_members
            SET last_read_message_id = COALESCE((
                SELECT MAX(m.id)
                FROM messages m
                WHERE m.conversation_id = conversation_members.conversation_id
            ), 0);
            """;
        alter.ExecuteNonQuery();
    }

    private static void MigrateUserTheme(SqliteConnection conn)
    {
        using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT COUNT(*)
                FROM pragma_table_info('users')
                WHERE name = 'theme';
                """;

            if ((long)check.ExecuteScalar()! > 0)
                return;
        }

        using var alter = conn.CreateCommand();
        alter.CommandText = "ALTER TABLE users ADD COLUMN theme TEXT;";
        alter.ExecuteNonQuery();
    }

    private static void MigrateMessageChanges(SqliteConnection conn)
    {
        using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT sql
                FROM sqlite_master
                WHERE type = 'table'
                  AND name = 'message_changes';
                """;

            string? schema = check.ExecuteScalar() as string;

            if (schema is null ||
                schema.Contains("'reaction'", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys=OFF;";
            pragma.ExecuteNonQuery();
        }

        try
        {
            using var transaction = conn.BeginTransaction();
            using var migration = conn.CreateCommand();

            migration.Transaction = transaction;
            migration.CommandText = """
                CREATE TABLE message_changes_new (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    seq INTEGER NOT NULL,
                    conversation_id INTEGER NOT NULL REFERENCES conversations(id),
                    message_id INTEGER NOT NULL REFERENCES messages(id),
                    change_type TEXT NOT NULL
                        CHECK (change_type IN ('create', 'edit', 'delete', 'reaction')),
                    actor_id INTEGER NOT NULL REFERENCES users(id),
                    text TEXT,
                    created_at INTEGER NOT NULL,
                    UNIQUE(conversation_id, seq)
                );

                INSERT INTO message_changes_new (
                    id,
                    seq,
                    conversation_id,
                    message_id,
                    change_type,
                    actor_id,
                    text,
                    created_at
                )
                SELECT
                    id,
                    seq,
                    conversation_id,
                    message_id,
                    change_type,
                    actor_id,
                    text,
                    created_at
                FROM message_changes;

                DROP TABLE message_changes;

                ALTER TABLE message_changes_new
                RENAME TO message_changes;

                CREATE INDEX idx_message_changes_history
                ON message_changes(conversation_id, seq);
                """;

            migration.ExecuteNonQuery();
            transaction.Commit();
        }
        finally
        {
            using var pragma = conn.CreateCommand();
            pragma.CommandText = "PRAGMA foreign_keys=ON;";
            pragma.ExecuteNonQuery();
        }
    }
}
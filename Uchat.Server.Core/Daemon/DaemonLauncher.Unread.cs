using System.Text.Json;
using Microsoft.Data.Sqlite;
using Uchat.Shared.Protocol;

namespace Uchat.Server.Core.Daemon;

public static partial class DaemonLauncher
{
    // The client calls this when it shows a chat, so that chat stops counting as unread
    private static async Task HandleMarkReadAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<ConversationIdPayload>(Json);

        if (p is null || p.ConversationId <= 0)
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            if (!_conversations.MarkRead(p.ConversationId, currentUserId))
            {
                await Unauthorized(conn, env);
                return;
            }
        }
        catch (SqliteException)
        {
            await BadRequest(conn, env);
            return;
        }

        await Reply(conn, env, "ok", new { conversationId = p.ConversationId });
    }
}

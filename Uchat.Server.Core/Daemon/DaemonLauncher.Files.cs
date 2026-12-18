using System.Diagnostics;
using System.Text.Json;
using Uchat.Shared.Protocol;

namespace Uchat.Server.Core.Daemon;

public static partial class DaemonLauncher
{
    private record FileInfoPayload(long FileId);

    private static async Task HandleFileInfoAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long userId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<FileInfoPayload>(Json);

        if (p is null || p.FileId <= 0)
        {
            await BadRequest(conn, env);
            return;
        }

        var file = _files.GetById(p.FileId);

        if (file is null)
        {
            await Reply(conn, env, "error",
                new { code = "file_not_found" });
            return;
        }

        if (!_conversations.GetMemberIds(file.ConversationId)
            .Contains(userId))
        {
            await Unauthorized(conn, env);
            return;
        }

        await Reply(conn, env, "ok", new
        {
            file.Id,
            file.ConversationId,
            file.SenderId,
            file.FileName,
            file.ContentType,
            file.Size,
            file.CreatedAt
        });
    }

    // An upload that was never completed would keep its FileStream open
    // and its .part file on disk forever, so drop it when the client goes.
    private static async Task AbortUploadsAsync(ClientConnection conn)
    {
        foreach (var (transferId, session) in _uploads)
        {
            if (session.Owner != conn ||
                !_uploads.TryRemove(transferId, out _))
            {
                continue;
            }

            await session.Lock.WaitAsync();

            try
            {
                await session.Stream.DisposeAsync();

                if (File.Exists(session.TemporaryPath))
                    File.Delete(session.TemporaryPath);
            }
            catch (IOException ex)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                session.Lock.Release();
            }
        }
    }
}

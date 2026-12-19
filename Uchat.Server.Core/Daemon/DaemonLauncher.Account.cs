using System.Text.Json;
using Microsoft.Data.Sqlite;
using Uchat.Server.Data;
using Uchat.Shared.Protocol;

namespace Uchat.Server.Core.Daemon;

public static partial class DaemonLauncher
{
    private record ChangeUsernamePayload(string NewUsername);
    private record ChangePasswordPayload(string CurrentPassword, string NewPassword);
    private record SetThemePayload(string Theme);

    private static async Task HandleSetThemeAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<SetThemePayload>(Json);
        string theme = p?.Theme?.Trim() ?? string.Empty;

        // The server only stores the name; the client knows what each theme looks like
        if (theme.Length == 0 ||
            theme.Length > UserRepository.MaxThemeLength ||
            !theme.All(char.IsLetterOrDigit))
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            _users.SetTheme(currentUserId, theme);
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or SqliteException)
        {
            await BadRequest(conn, env);
            return;
        }

        await Reply(conn, env, "ok", new { theme });
    }

    private static async Task HandleChangeUsernameAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<ChangeUsernamePayload>(Json);
        string newUsername = p?.NewUsername?.Trim() ?? string.Empty;

        if (newUsername.Length < UserRepository.MinUsernameLength ||
            newUsername.Length > UserRepository.MaxUsernameLength ||
            newUsername.Any(char.IsWhiteSpace))
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            if (!_users.ChangeUsername(currentUserId, newUsername))
            {
                await Reply(conn, env, "error",
                    new { code = "username_taken" });
                return;
            }
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or SqliteException)
        {
            await BadRequest(conn, env);
            return;
        }

        await Reply(conn, env, "ok",
            new { userId = currentUserId, username = newUsername });
    }

    private static async Task HandleChangePasswordAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<ChangePasswordPayload>(Json);

        if (p is null ||
            string.IsNullOrEmpty(p.CurrentPassword) ||
            p.NewPassword is null ||
            p.NewPassword.Length < UserRepository.MinPasswordLength)
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            if (!_users.ChangePassword(
                    currentUserId,
                    p.CurrentPassword,
                    p.NewPassword))
            {
                await Reply(conn, env, "error",
                    new { code = "invalid_credentials" });
                return;
            }
        }
        catch (Exception ex) when (
            ex is KeyNotFoundException or SqliteException)
        {
            await BadRequest(conn, env);
            return;
        }

        await Reply(conn, env, "ok", new { });
    }
}
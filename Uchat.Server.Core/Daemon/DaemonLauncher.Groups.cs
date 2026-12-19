using System.Text.Json;
using Microsoft.Data.Sqlite;
using Uchat.Server.Data;
using Uchat.Shared.Protocol;

namespace Uchat.Server.Core.Daemon;

public static partial class DaemonLauncher
{
    private static GroupRepository _groups = null!;

    private record CreateGroupPayload(string Title, List<long> MemberIds);
    private record AddGroupMembersPayload(long ConversationId, List<long> UserIds);
    private record ConversationIdPayload(long ConversationId);

    private static async Task HandleCreateGroupAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<CreateGroupPayload>(Json);

        if (p is null ||
            string.IsNullOrWhiteSpace(p.Title) ||
            p.Title.Trim().Length > GroupRepository.MaxTitleLength ||
            p.MemberIds is null ||
            p.MemberIds.Count == 0 ||
            p.MemberIds.Any(id => id <= 0))
        {
            await BadRequest(conn, env);
            return;
        }

        long conversationId;

        try
        {
            conversationId = _groups.Create(
                currentUserId,
                p.Title,
                p.MemberIds);
        }
        catch (Exception ex) when (
            ex is ArgumentException or
            KeyNotFoundException or
            SqliteException)
        {
            await BadRequest(conn, env);
            return;
        }

        var group = new ConversationSummaryDto(
            conversationId,
            p.Title.Trim(),
            IsGroup: true);

        var members = _conversations.GetMemberIds(conversationId);

        await BroadcastToMembersAsync(
            members,
            new Envelope(
                "conversation_added",
                "",
                JsonSerializer.SerializeToElement(group, Json)),
            currentUserId);

        await Reply(conn, env, "ok", group);
    }

    private static async Task HandleAddGroupMembersAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<AddGroupMembersPayload>(Json);

        if (p is null ||
            p.ConversationId <= 0 ||
            p.UserIds is null ||
            p.UserIds.Count == 0 ||
            p.UserIds.Any(id => id <= 0))
        {
            await BadRequest(conn, env);
            return;
        }

        List<long> added;
        List<UserSummaryDto> members;
        string title;

        try
        {
            added = _groups.AddMembers(
                p.ConversationId,
                currentUserId,
                p.UserIds);

            members = _groups.GetMembers(p.ConversationId, currentUserId);
            title = _groups.GetTitle(p.ConversationId) ?? string.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            await Unauthorized(conn, env);
            return;
        }
        catch (KeyNotFoundException)
        {
            await Reply(conn, env, "error",
                new { code = "not_found" });
            return;
        }
        catch (Exception ex) when (
            ex is ArgumentException or
            SqliteException)
        {
            await BadRequest(conn, env);
            return;
        }

        var membersChanged = new
        {
            conversationId = p.ConversationId,
            members
        };

        if (added.Count > 0)
        {
            await BroadcastToMembersAsync(
                added,
                new Envelope(
                    "conversation_added",
                    "",
                    JsonSerializer.SerializeToElement(
                        new ConversationSummaryDto(
                            p.ConversationId,
                            title,
                            IsGroup: true),
                        Json)));

            await BroadcastToMembersAsync(
                members.Select(m => m.UserId),
                new Envelope(
                    "group_members_changed",
                    "",
                    JsonSerializer.SerializeToElement(membersChanged, Json)),
                currentUserId);
        }

        await Reply(conn, env, "ok", membersChanged);
    }

    private static async Task HandleListMembersAsync(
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
            var members = _groups.GetMembers(p.ConversationId, currentUserId);

            await Reply(conn, env, "ok", new
            {
                conversationId = p.ConversationId,
                members
            });
        }
        catch (UnauthorizedAccessException)
        {
            await Unauthorized(conn, env);
        }
    }
}
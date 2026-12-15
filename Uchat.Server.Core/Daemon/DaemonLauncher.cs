
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using System.Text.Json;
using Uchat.Shared.Protocol;
using Uchat.Server.Core.Security;
using Uchat.Server.Data;

namespace Uchat.Server.Core.Daemon;

public static class DaemonLauncher
{
    private const string DaemonEnvVar = "UCHAT_DAEMON";

    public static bool IsDaemon =>
        Environment.GetEnvironmentVariable(DaemonEnvVar) == "1";

    public static int StartDetached(int port)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!);

        info.ArgumentList.Add(port.ToString());
        info.UseShellExecute = false;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.Environment[DaemonEnvVar] = "1";

        using var child = Process.Start(info)!;

        return child.Id;
    }

    private static readonly ConcurrentDictionary<
        long,
        ConcurrentDictionary<ClientConnection, byte>
    > _onlineUsers = new();

    private static void RegisterConnection(ClientConnection conn)
    {
        if (conn.AuthenticatedUserId is not long userId)
            return;

        var connections = _onlineUsers.GetOrAdd(
            userId,
            _ => new ConcurrentDictionary<ClientConnection, byte>());

        connections.TryAdd(conn, 0);
    }

    private static void RemoveConnection(ClientConnection conn)
    {
        if (conn.AuthenticatedUserId is not long userId)
            return;

        if (_onlineUsers.TryGetValue(userId, out var connections))
        {
            connections.TryRemove(conn, out _);

            if (connections.IsEmpty)
                _onlineUsers.TryRemove(
                    new KeyValuePair<long, ConcurrentDictionary<ClientConnection, byte>>(
                        userId, connections));
        }
    }

    public static void RunDaemon(int port)
    {
        using var cts = new CancellationTokenSource();
        using var certificate = CertificateManager.GetOrCreate();

        using var sighup = PosixSignalRegistration.Create(
            PosixSignal.SIGHUP,
            ctx =>
            {
                ctx.Cancel = true;
                cts.Cancel();
            });

        using var sigterm = PosixSignalRegistration.Create(
            PosixSignal.SIGTERM,
            ctx =>
            {
                ctx.Cancel = true;
                cts.Cancel();
            });

        var listener = new TcpListener(IPAddress.Any, port);
        var db = new Database("uchat.db");

        db.EnsureCreated();

        _users = new UserRepository(db);
        _conversations = new ConversationRepository(db);
        _messages = new MessageRepository(db);

        listener.Start();

        try
        {
            AcceptLoopAsync(listener, certificate, cts.Token)
                .GetAwaiter()
                .GetResult();
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task AcceptLoopAsync(
        TcpListener listener,
        X509Certificate2 certificate,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await listener.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException) when (ct.IsCancellationRequested)
            {
                break;
            }

            _ = HandleClientAsync(client, certificate, ct);
        }
    }

    private static async Task HandleClientAsync(
        TcpClient client,
        X509Certificate2 certificate,
        CancellationToken ct)
    {
        ClientConnection? conn = null;

        try
        {
            var sslStream = new SslStream(
                client.GetStream(),
                leaveInnerStreamOpen: false);

            await sslStream.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    EnabledSslProtocols =
                        SslProtocols.Tls12 | SslProtocols.Tls13,
                    ClientCertificateRequired = false
                },
                ct);

            conn = new ClientConnection(client, sslStream, ct);

            await conn.RunAsync(HandleAsync);
        }
        catch (Exception ex) when (
            ex is AuthenticationException or
            IOException or
            SocketException or
            OperationCanceledException or
            ObjectDisposedException)
        {
            Debug.WriteLine(ex);
        }
        finally
        {
            if (conn is not null)
            {
                RemoveConnection(conn);
                await conn.DisposeAsync();
            }
            else
            {
                client.Dispose();
            }
        }
    }

    private static UserRepository _users = null!;
    private static ConversationRepository _conversations = null!;
    private static MessageRepository _messages = null!;

    private record AuthPayload(string Username, string Password);
    private record SearchUsersPayload(string Query);
    private record UserIdPayload(long UserId);
    private record CreateConversationPayload(long UserId);
    private record SendMessagePayload(long ConversationId, string Text);
    private record HistoryPayload(long ConversationId, long AfterSequence);

    private record EditMessagePayload(
        long ConversationId,
        long MessageId,
        string Text);

    private record DeleteMessagePayload(
        long ConversationId,
        long MessageId);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static Task HandleAsync(ClientConnection conn, Envelope env)
    {
        switch (env.Type)
        {
            case "register":
            case "login":
                {
                    var p = env.Payload?.Deserialize<AuthPayload>(Json);

                    if (p is null ||
                        string.IsNullOrWhiteSpace(p.Username) ||
                        p.Password is not { Length: >= 6 })
                    {
                        return Reply(conn, env, "error",
                            new { code = "bad_request" });
                    }

                    long? id = env.Type == "register"
                        ? _users.Register(p.Username.Trim(), p.Password)
                        : _users.Login(p.Username.Trim(), p.Password);

                    if (id is null)
                    {
                        return Reply(conn, env, "error",
                            new
                            {
                                code = env.Type == "register"
                                    ? "username_taken"
                                    : "invalid_credentials"
                            });
                    }

                    conn.Authenticate(id.Value);
                    RegisterConnection(conn);

                    return Reply(conn, env, "ok",
                        new { userId = id.Value });
                }

            case "search_users":
                {
                    if (conn.AuthenticatedUserId is not long currentUserId)
                        return Unauthorized(conn, env);

                    var p = env.Payload?.Deserialize<SearchUsersPayload>(Json);

                    if (p is null || string.IsNullOrWhiteSpace(p.Query))
                        return BadRequest(conn, env);

                    var users = _users.SearchUsers(
                        p.Query.Trim(),
                        currentUserId);

                    return Reply(conn, env, "ok", new { users });
                }

            case "list_conversations":
                {
                    if (conn.AuthenticatedUserId is not long currentUserId)
                        return Unauthorized(conn, env);

                    var conversations =
                        _conversations.ListConversations(currentUserId);

                    return Reply(conn, env, "ok", new { conversations });
                }

            case "open_conversation":
            case "create_conversation":
                {
                    if (conn.AuthenticatedUserId is not long currentUserId)
                        return Unauthorized(conn, env);

                    var p = env.Payload?.Deserialize<UserIdPayload>(Json);

                    if (p is null ||
                        p.UserId <= 0 ||
                        p.UserId == currentUserId)
                        return BadRequest(conn, env);

                    try
                    {
                        long conversationId =
                            _conversations.GetOrCreateDirect(
                                currentUserId,
                                p.UserId);

                        if (env.Type == "create_conversation")
                        {
                            return Reply(conn, env, "ok",
                                new { conversationId });
                        }

                        var conversation = _conversations
                            .ListConversations(currentUserId)
                            .First(c => c.ConversationId == conversationId);

                        return Reply(conn, env, "ok", conversation);
                    }
                    catch (Microsoft.Data.Sqlite.SqliteException)
                    {
                        return BadRequest(conn, env);
                    }
                }

            case "send_message":
                return HandleSendMessageAsync(conn, env);

            case "edit_message":
                return HandleEditMessageAsync(conn, env);

            case "delete_message":
                return HandleDeleteMessageAsync(conn, env);

            case "get_history":
            case "history":
                {
                    if (conn.AuthenticatedUserId is not long currentUserId)
                        return Unauthorized(conn, env);

                    var p = env.Payload?.Deserialize<HistoryPayload>(Json);

                    if (p is null ||
                        p.ConversationId <= 0 ||
                        p.AfterSequence < 0)
                        return BadRequest(conn, env);

                    try
                    {
                        var changes = _messages.GetHistory(
                            p.ConversationId,
                            currentUserId,
                            p.AfterSequence);

                        return Reply(conn, env, "ok",
                            new { changes });
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Unauthorized(conn, env);
                    }
                }

            default:
                return Reply(conn, env, "error",
                    new
                    {
                        code = "unknown_type",
                        message = env.Type
                    });
        }
    }

    private static async Task HandleSendMessageAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<SendMessagePayload>(Json);

        if (p is null ||
            p.ConversationId <= 0 ||
            string.IsNullOrWhiteSpace(p.Text))
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            var message = _messages.SaveMessage(
                p.ConversationId,
                currentUserId,
                p.Text);

            var members = _conversations.GetMemberIds(
                p.ConversationId);

            var notification = new Envelope(
                "new_message",
                "",
                JsonSerializer.SerializeToElement(message, Json));

            await BroadcastToMembersAsync(
                members,
                notification,
                currentUserId);

            await Reply(conn, env, "ok", message);
        }
        catch (UnauthorizedAccessException)
        {
            await Unauthorized(conn, env);
        }
    }

    private static async Task HandleEditMessageAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<EditMessagePayload>(Json);

        if (p is null ||
            p.ConversationId <= 0 ||
            p.MessageId <= 0 ||
            string.IsNullOrWhiteSpace(p.Text))
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            var change = _messages.EditMessage(
                p.ConversationId,
                p.MessageId,
                currentUserId,
                p.Text);

            var members = _conversations.GetMemberIds(
                p.ConversationId);

            var notification = new Envelope(
                "message_changed",
                "",
                JsonSerializer.SerializeToElement(change, Json));

            await BroadcastToMembersAsync(members, notification);

            await Reply(conn, env, "ok", change);
        }
        catch (UnauthorizedAccessException)
        {
            await Unauthorized(conn, env);
        }
        catch (KeyNotFoundException)
        {
            await Reply(conn, env, "error",
                new { code = "message_not_found" });
        }
        catch (InvalidOperationException)
        {
            await Reply(conn, env, "error",
                new { code = "message_already_deleted" });
        }
        catch (ArgumentException)
        {
            await BadRequest(conn, env);
        }
    }

    private static async Task HandleDeleteMessageAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<DeleteMessagePayload>(Json);

        if (p is null ||
            p.ConversationId <= 0 ||
            p.MessageId <= 0)
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            var change = _messages.DeleteMessage(
                p.ConversationId,
                p.MessageId,
                currentUserId);

            var members = _conversations.GetMemberIds(
                p.ConversationId);

            var notification = new Envelope(
                "message_changed",
                "",
                JsonSerializer.SerializeToElement(change, Json));

            await BroadcastToMembersAsync(members, notification);

            await Reply(conn, env, "ok", change);
        }
        catch (UnauthorizedAccessException)
        {
            await Unauthorized(conn, env);
        }
        catch (KeyNotFoundException)
        {
            await Reply(conn, env, "error",
                new { code = "message_not_found" });
        }
        catch (InvalidOperationException)
        {
            await Reply(conn, env, "error",
                new { code = "message_already_deleted" });
        }
    }

    private static async Task BroadcastToMembersAsync(
        IEnumerable<long> memberIds,
        Envelope notification,
        long? excludedUserId = null)
    {
        foreach (long memberId in memberIds)
        {
            if (excludedUserId == memberId)
                continue;

            if (!_onlineUsers.TryGetValue(
                memberId,
                out var connections))
                continue;

            foreach (var recipient in connections.Keys)
            {
                try
                {
                    await recipient.SendAsync(notification);
                }
                catch (Exception ex) when (
                    ex is IOException or
                    SocketException or
                    ObjectDisposedException or
                    OperationCanceledException)
                {
                    Debug.WriteLine(ex);
                }
            }
        }
    }

    private static Task Unauthorized(
        ClientConnection conn,
        Envelope env) =>
        Reply(conn, env, "error",
            new { code = "unauthorized" });

    private static Task BadRequest(
        ClientConnection conn,
        Envelope env) =>
        Reply(conn, env, "error",
            new { code = "bad_request" });

    private static Task Reply(
        ClientConnection conn,
        Envelope req,
        string type,
        object payload) =>
        conn.SendAsync(new Envelope(
            type,
            req.RequestId,
            JsonSerializer.SerializeToElement(payload, Json)));
}

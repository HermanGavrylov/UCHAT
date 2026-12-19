
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using System.Text.Json;
using Uchat.Shared.Protocol;
using Uchat.Server.Core.Security;
using Uchat.Server.Data;

namespace Uchat.Server.Core.Daemon;

public static partial class DaemonLauncher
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

    private static UserRepository _users = null!;
    private static ConversationRepository _conversations = null!;
    private static MessageRepository _messages = null!;
    private static FileRepository _files = null!;
    private static FileStorage _fileStorage = null!;

    private const int ChunkSize = 32 * 1024;
    private const long MaxFileSize = 25 * 1024 * 1024;

    private static readonly ConcurrentDictionary<string, UploadSession>
        _uploads = new();

    private sealed class UploadSession(
        ClientConnection owner,
        long userId,
        long conversationId,
        string fileName,
        string contentType,
        string temporaryPath,
        long expectedSize,
        FileStream stream)
    {
        public ClientConnection Owner { get; } = owner;
        public long UserId { get; } = userId;
        public long ConversationId { get; } = conversationId;
        public string FileName { get; } = fileName;
        public string ContentType { get; } = contentType;
        public string TemporaryPath { get; } = temporaryPath;
        public long ExpectedSize { get; } = expectedSize;
        public FileStream Stream { get; } = stream;

        public long ReceivedBytes { get; set; }

        public SemaphoreSlim Lock { get; } = new(1, 1);
    }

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

    private record SetReactionPayload(
        long ConversationId,
        long MessageId,
        string Emoji);

    private record BeginUploadPayload(
        long ConversationId,
        string FileName,
        long Size,
        string ContentType);

    private record UploadChunkPayload(
        string TransferId,
        long Offset,
        string Data);

    private record CompleteUploadPayload(
        string TransferId);

    private record DownloadFilePayload(
        long FileId);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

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
        _files = new FileRepository(db);
        _groups = new GroupRepository(db);
        _fileStorage = new FileStorage("uploads");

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
                await AbortUploadsAsync(conn);
                RemoveConnection(conn);
                await conn.DisposeAsync();
            }
            else
            {
                client.Dispose();
            }
        }
    }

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

                    // The theme belongs to the account, so every client gets it back at login
                    return Reply(conn, env, "ok",
                        new { userId = id.Value, theme = _users.GetTheme(id.Value) });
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
            case "set_reaction":
                return HandleSetReactionAsync(conn, env);

            case "begin_upload":
                return HandleBeginUploadAsync(conn, env);

            case "upload_chunk":
                return HandleUploadChunkAsync(conn, env);

            case "complete_upload":
                return HandleCompleteUploadAsync(conn, env);

            case "download_file":
                return HandleDownloadFileAsync(conn, env);

            case "file_info":
                return HandleFileInfoAsync(conn, env);

            case "create_group":
                return HandleCreateGroupAsync(conn, env);

            case "add_group_members":
                return HandleAddGroupMembersAsync(conn, env);

            case "list_members":
                return HandleListMembersAsync(conn, env);

            case "change_username":
                return HandleChangeUsernameAsync(conn, env);

            case "change_password":
                return HandleChangePasswordAsync(conn, env);

            case "set_theme":
                return HandleSetThemeAsync(conn, env);

            case "mark_read":
                return HandleMarkReadAsync(conn, env);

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

    private static async Task HandleBeginUploadAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long userId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<BeginUploadPayload>(Json);

        if (p is null ||
            p.ConversationId <= 0 ||
            p.Size < 0 ||
            p.Size > MaxFileSize ||
            string.IsNullOrWhiteSpace(p.FileName) ||
            string.IsNullOrWhiteSpace(p.ContentType) ||
            p.FileName.Length > 255 ||
            p.ContentType.Length > 128 ||
            Path.GetFileName(p.FileName) != p.FileName ||
            p.FileName.Contains('\\') ||
            p.FileName.Contains('/'))
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            if (!_conversations.GetMemberIds(p.ConversationId)
                .Contains(userId))
            {
                await Unauthorized(conn, env);
                return;
            }

            string transferId = Guid.NewGuid().ToString("N");
            string temporaryPath = _fileStorage.CreateTemporaryPath();

            var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                ChunkSize,
                FileOptions.Asynchronous);

            var session = new UploadSession(
                conn,
                userId,
                p.ConversationId,
                p.FileName,
                p.ContentType,
                temporaryPath,
                p.Size,
                stream);

            if (!_uploads.TryAdd(transferId, session))
            {
                await stream.DisposeAsync();
                File.Delete(temporaryPath);

                await Reply(conn, env, "error",
                    new { code = "upload_initialization_failed" });

                return;
            }

            await Reply(conn, env, "ok", new
            {
                transferId,
                chunkSize = ChunkSize
            });
        }
        catch (UnauthorizedAccessException)
        {
            await Unauthorized(conn, env);
        }
        catch (IOException ex)
        {
            Debug.WriteLine(ex);

            await Reply(conn, env, "error",
                new { code = "upload_initialization_failed" });
        }
    }

    private static async Task HandleUploadChunkAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long userId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<UploadChunkPayload>(Json);

        if (p is null ||
            string.IsNullOrWhiteSpace(p.TransferId) ||
            p.Offset < 0 ||
            string.IsNullOrEmpty(p.Data))
        {
            await BadRequest(conn, env);
            return;
        }

        if (!_uploads.TryGetValue(p.TransferId, out var session) ||
            session.UserId != userId ||
            session.Owner != conn)
        {
            await Reply(conn, env, "error",
                new { code = "upload_not_found" });
            return;
        }

        await session.Lock.WaitAsync();

        try
        {
            byte[] data;

            try
            {
                data = Convert.FromBase64String(p.Data);
            }
            catch (FormatException)
            {
                await BadRequest(conn, env);
                return;
            }

            if (data.Length == 0 ||
                data.Length > ChunkSize ||
                p.Offset != session.ReceivedBytes ||
                session.ReceivedBytes + data.Length > session.ExpectedSize)
            {
                await BadRequest(conn, env);
                return;
            }

            await session.Stream.WriteAsync(data);

            session.ReceivedBytes += data.Length;

            await Reply(conn, env, "ok", new
            {
                transferId = p.TransferId,
                receivedBytes = session.ReceivedBytes
            });
        }
        catch (IOException ex)
        {
            Debug.WriteLine(ex);

            await Reply(conn, env, "error",
                new { code = "upload_write_failed" });
        }
        finally
        {
            session.Lock.Release();
        }
    }

    private static async Task HandleCompleteUploadAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long userId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<CompleteUploadPayload>(Json);

        if (p is null || string.IsNullOrWhiteSpace(p.TransferId))
        {
            await BadRequest(conn, env);
            return;
        }

        if (!_uploads.TryGetValue(p.TransferId, out var session) ||
            session.UserId != userId ||
            session.Owner != conn)
        {
            await Reply(conn, env, "error",
                new { code = "upload_not_found" });
            return;
        }

        await session.Lock.WaitAsync();

        bool keepSession = false;
        bool metadataSaved = false;
        string? permanentPath = null;

        try
        {
            if (session.ReceivedBytes != session.ExpectedSize)
            {
                keepSession = true;

                await Reply(conn, env, "error",
                    new { code = "incomplete_upload" });

                return;
            }

            await session.Stream.FlushAsync();
            await session.Stream.DisposeAsync();

            string sha256;

            await using (var input = File.OpenRead(session.TemporaryPath))
            {
                byte[] hash = await SHA256.HashDataAsync(input);
                sha256 = Convert.ToHexString(hash);
            }

            string storageName = _fileStorage.CreateStorageName();
            permanentPath = _fileStorage.CreatePermanentPath(storageName);

            File.Move(session.TemporaryPath, permanentPath);

            var file = _files.Save(
                session.ConversationId,
                userId,
                session.FileName,
                storageName,
                session.ContentType,
                session.ExpectedSize,
                sha256);

            metadataSaved = true;

            var members = _conversations.GetMemberIds(
                session.ConversationId);

            var notification = new Envelope(
                "file_shared",
                "",
                JsonSerializer.SerializeToElement(file, Json));

            await BroadcastToMembersAsync(members, notification);

            await Reply(conn, env, "ok", new
            {
                file.Id,
                file.ConversationId,
                file.SenderId,
                file.FileName,
                file.ContentType,
                file.Size,
                file.Sha256,
                file.CreatedAt
            });
        }
        catch (Exception ex) when (
            ex is IOException or
            Microsoft.Data.Sqlite.SqliteException or
            UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);

            await Reply(conn, env, "error",
                new { code = "upload_completion_failed" });
        }
        finally
        {
            session.Lock.Release();

            if (!keepSession)
            {
                _uploads.TryRemove(p.TransferId, out _);

                await session.Stream.DisposeAsync();

                if (File.Exists(session.TemporaryPath))
                    File.Delete(session.TemporaryPath);

                if (!metadataSaved &&
                    permanentPath is not null &&
                    File.Exists(permanentPath))
                {
                    File.Delete(permanentPath);
                }
            }
        }
    }

    private static async Task HandleDownloadFileAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long userId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<DownloadFilePayload>(Json);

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

        if (!Guid.TryParseExact(file.StorageName, "N", out _))
        {
            await Reply(conn, env, "error",
                new { code = "invalid_file_storage_name" });
            return;
        }

        string path = _fileStorage.CreatePermanentPath(file.StorageName);

        if (!File.Exists(path))
        {
            await Reply(conn, env, "error",
                new { code = "file_missing_on_disk" });
            return;
        }

        string transferId = Guid.NewGuid().ToString("N");

        try
        {
            await Reply(conn, env, "ok", new
            {
                transferId,
                file.Id,
                file.FileName,
                file.ContentType,
                file.Size,
                file.Sha256,
                chunkSize = ChunkSize
            });

            await using var input = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                ChunkSize,
                FileOptions.Asynchronous);

            byte[] buffer = new byte[ChunkSize];
            long offset = 0;

            while (true)
            {
                int count = await input.ReadAsync(buffer);

                if (count == 0)
                    break;

                string data = Convert.ToBase64String(
                    buffer,
                    0,
                    count);

                var chunk = new Envelope(
                    "download_chunk",
                    env.RequestId,
                    JsonSerializer.SerializeToElement(new
                    {
                        transferId,
                        fileId = file.Id,
                        offset,
                        data
                    }, Json));

                await conn.SendAsync(chunk);

                offset += count;
            }

            await conn.SendAsync(new Envelope(
                "download_complete",
                env.RequestId,
                JsonSerializer.SerializeToElement(new
                {
                    transferId,
                    fileId = file.Id,
                    totalBytes = offset
                }, Json)));
        }
        catch (Exception ex) when (
            ex is IOException or
            OperationCanceledException or
            ObjectDisposedException)
        {
            Debug.WriteLine(ex);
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


    private static async Task HandleSetReactionAsync(
        ClientConnection conn,
        Envelope env)
    {
        if (conn.AuthenticatedUserId is not long currentUserId)
        {
            await Unauthorized(conn, env);
            return;
        }

        var p = env.Payload?.Deserialize<SetReactionPayload>(Json);

        if (p is null ||
            p.ConversationId <= 0 ||
            p.MessageId <= 0 ||
            string.IsNullOrWhiteSpace(p.Emoji))
        {
            await BadRequest(conn, env);
            return;
        }

        try
        {
            var change = _messages.SetReaction(
                p.ConversationId,
                p.MessageId,
                currentUserId,
                p.Emoji);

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
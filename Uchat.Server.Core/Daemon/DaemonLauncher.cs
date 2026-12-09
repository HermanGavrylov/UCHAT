using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using Uchat.Shared.Protocol;
using Uchat.Server.Data;

namespace Uchat.Server.Core.Daemon
{
    public static class DaemonLauncher
    {
        private const string DaemonEnvVar = "UCHAT_DAEMON";
        public static bool IsDaemon => Environment.GetEnvironmentVariable(DaemonEnvVar) == "1";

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

        public static void RunDaemon(int port)
        {
            using var cts = new CancellationTokenSource();
            using var sighup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, ctx => ctx.Cancel = true);
            using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
            {
                ctx.Cancel = true;
                cts.Cancel();
            });

            var listener = new TcpListener(IPAddress.Any, port);
            var db = new Uchat.Server.Data.Database("uchat.db");
            db.EnsureCreated();
            _users = new UserRepository(db);
            listener.Start();
            try { AcceptLoopAsync(listener, cts.Token).GetAwaiter().GetResult(); }
            finally { listener.Stop(); }
        }

        private static async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(ct); }
                catch (OperationCanceledException) { break; }

                var conn = new ClientConnection(client, ct);
                _ = Task.Run(() => conn.RunAsync(HandleAsync));
            }
        }
        private static UserRepository _users = null!;

        private record AuthPayload(string Username, string Password);
        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

        private static Task HandleAsync(ClientConnection conn, Envelope env)
        {
            switch (env.Type)
            {
                case "register":
                case "login":
                    var p = env.Payload?.Deserialize<AuthPayload>(Json);
                    if (p is null || string.IsNullOrWhiteSpace(p.Username) || p.Password is not { Length: >= 6 })
                        return Reply(conn, env, "error", new { code = "bad_request", message = "Username and password (6+) required" });
                    long? id = env.Type == "register" ? _users.Register(p.Username.Trim(), p.Password)
                                                      : _users.Login(p.Username.Trim(), p.Password);
                    return id is null
                        ? Reply(conn, env, "error", env.Type == "register"
                            ? new { code = "username_taken", message = "Username already exists" }
                            : new { code = "invalid_credentials", message = "Wrong username or password" })
                        : Reply(conn, env, "ok", new { userId = id });
                default:
                    return Reply(conn, env, "error", new { code = "unknown_type", message = env.Type });
            }
        }

        private static Task Reply(ClientConnection conn, Envelope req, string type, object payload) =>
            conn.SendAsync(new Envelope(type, req.RequestId, JsonSerializer.SerializeToElement(payload)));
    }
}
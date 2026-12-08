using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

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
        private static Task HandleAsync(ClientConnection conn, Uchat.Shared.Protocol.Envelope env)
            => conn.SendAsync(env);
    }
}
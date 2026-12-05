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
            using var sighup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, ctx => ctx.Cancel = true);
            var listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            Thread.Sleep(Timeout.Infinite);
        }
    }
}
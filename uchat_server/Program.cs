using Uchat.Server.Core.Daemon;

namespace Uchat.Server
{

    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (!TryParsePort(args, out int port))
            {
                Console.WriteLine("usage: uchat_server <port>");
                return 1;
            }
            else if (DaemonLauncher.IsDaemon)
            {
                DaemonLauncher.RunDaemon(port);
                return 0;
            }
            else
            {
                int pid = DaemonLauncher.StartDetached(port);
                Console.WriteLine(pid);
                return 0;
            }
        }

        private static bool TryParsePort(string[] args, out int port)
        {
            if (args.Length != 1)
            {
                port = 0;
                return false;
            }
            else
            {
                return int.TryParse(args[0], out port) && port >= 1 && port <= 65535;
            }
        }
    }
}
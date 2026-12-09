using Avalonia;
using System;
using uchat.Services;

namespace uchat;

sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!ServerEndpoint.TryParse(args, out _))
        {
            Console.Error.WriteLine("usage: uchat <server-ip> <port>");
            return 1;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using uchat.ViewModels;
using uchat.Services;
using uchat.Themes;
using uchat.Views;

namespace uchat;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ThemeManager.ApplyDefault();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            ServerEndpoint.TryParse(desktop.Args, out ServerEndpoint? endpoint))
        {
            var connection = new ClientConnectionService(endpoint);
            var authService = new TcpAuthenticationService(connection);
            var reconnectService = new ReconnectService(connection, authService);
            var fileService = new TcpFileService(connection);

            var main = new MainViewModel(
                authService,
                user => new TcpChatService(connection),
                reconnectService,
                fileService);

            desktop.MainWindow = new MainWindow
            {
                DataContext = main
            };

            desktop.Exit += (_, _) =>
            {
                main.Dispose();
                fileService.Dispose();
                reconnectService.Dispose();
                connection.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
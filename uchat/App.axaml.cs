
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using uchat.ViewModels;
using uchat.Services;
using uchat.Views;

namespace uchat;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            ServerEndpoint.TryParse(desktop.Args, out ServerEndpoint? endpoint))
        {
            var connection = new ClientConnectionService(endpoint);

            var main = new MainViewModel(
                new TcpAuthenticationService(connection),
                user => new TcpChatService(connection)
            );

            desktop.MainWindow = new MainWindow
            {
                DataContext = main
            };

            desktop.Exit += (_, _) =>
            {
                main.Dispose();
                connection.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}

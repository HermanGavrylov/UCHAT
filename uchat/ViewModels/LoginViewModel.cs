using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Services;

namespace uchat.ViewModels;

public partial class LoginViewModel : AuthViewModelBase
{
    private readonly IAuthenticationService _authService;
    private readonly Action<AuthenticatedUser> _onLogin;
    private readonly Action _onRegister;

    public LoginViewModel(IAuthenticationService authService, Action<AuthenticatedUser> onLogin, Action onRegister)
    {
        _authService = authService;
        _onLogin = onLogin;
        _onRegister = onRegister;
    }

    [RelayCommand]
    private async Task Login()
    {
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            ErrorMessage = "Please enter your username and password.";
            return;
        }

        var result = await RunAsync(() => _authService.LoginAsync(Username.Trim(), Password));

        if (result is { Success: true })
        {
            Password = string.Empty;
            _onLogin(result.User!);
        }
    }

    [RelayCommand]
    private void GoToRegister() => _onRegister();
}
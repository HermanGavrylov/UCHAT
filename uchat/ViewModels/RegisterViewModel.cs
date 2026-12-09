using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Services;

namespace uchat.ViewModels;

public partial class RegisterViewModel : AuthViewModelBase
{
    private readonly IAuthenticationService _authService;
    private readonly Action _onBack;

    [ObservableProperty] private string _confirmPassword = string.Empty;

    public RegisterViewModel(IAuthenticationService authService, Action onBack)
    {
        _authService = authService;
        _onBack = onBack;
    }

    [RelayCommand]
    private async Task Register()
    {
        if (string.IsNullOrWhiteSpace(Username) ||
            string.IsNullOrEmpty(Password) ||
            string.IsNullOrEmpty(ConfirmPassword))
        {
            ErrorMessage = "All fields are required.";
            return;
        }

        if (Password != ConfirmPassword)
        {
            ErrorMessage = "Passwords do not match.";
            return;
        }

        var result = await RunAsync(() => _authService.RegisterAsync(Username.Trim(), Password));

        if (result is { Success: true })
        {
            Password = string.Empty;
            ConfirmPassword = string.Empty;
            _onBack();
        }
    }

    [RelayCommand]
    private void BackToLogin() => _onBack();
}
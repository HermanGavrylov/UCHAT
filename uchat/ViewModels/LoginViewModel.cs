using System;
using CommunityToolkit.Mvvm.Input;

namespace uchat.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly Action _onLogin;
    private readonly Action _onRegister;

    public LoginViewModel(Action onLogin, Action onRegister)
    {
        _onLogin = onLogin;
        _onRegister = onRegister;
    }

    [RelayCommand]
    private void Login()
    {
        _onLogin();
    }

    [RelayCommand]
    private void GoToRegister()
    {
        _onRegister();
    }
}

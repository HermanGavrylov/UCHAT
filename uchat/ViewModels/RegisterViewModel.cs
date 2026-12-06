using System;
using CommunityToolkit.Mvvm.Input;

namespace uchat.ViewModels;

public partial class RegisterViewModel : ViewModelBase
{
    private readonly Action _onBack;

    public RegisterViewModel(Action onBack)
    {
        _onBack = onBack;
    }

    [RelayCommand]
    private void BackToLogin()
    {
        _onBack();
    }
}

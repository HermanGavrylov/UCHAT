using System;
using CommunityToolkit.Mvvm.Input;

namespace uchat.ViewModels;

public partial class ChatWindowViewModel : ViewModelBase
{
    private readonly Action _onBack;

    public ChatWindowViewModel(Action onBack)
    {
        _onBack = onBack;
    }

    [RelayCommand]
    private void Back()
    {
        _onBack();
    }
}

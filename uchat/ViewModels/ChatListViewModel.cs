using System;
using CommunityToolkit.Mvvm.Input;

namespace uchat.ViewModels;

public partial class ChatListViewModel : ViewModelBase
{
    private readonly Action _onOpenChat;

    public ChatListViewModel(Action onOpenChat)
    {
        _onOpenChat = onOpenChat;
    }

    [RelayCommand]
    private void OpenChat()
    {
        _onOpenChat();
    }
}

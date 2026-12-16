using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;
using uchat.Services;

namespace uchat.ViewModels;

public partial class ChatListViewModel : ViewModelBase, IRefreshable
{
    private readonly IChatService _chatService;
    private readonly Action<ConversationSummary> _onOpenChat;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private UserSummary? _selectedUser;
    [ObservableProperty] private ConversationSummary? _selectedConversation;

    public ObservableCollection<UserSummary> SearchResults { get; } = new();
    public ObservableCollection<ConversationSummary> Conversations { get; } = new();

    public ChatListViewModel(IChatService chatService, Action<ConversationSummary> onOpenChat)
    {
        _chatService = chatService;
        _onOpenChat = onOpenChat;
        _ = LoadConversationsAsync();
    }

    // After a reconnect: reload the list.
    public Task RefreshAsync() => LoadConversationsAsync();

    private async Task LoadConversationsAsync()
    {
        try
        {
            IReadOnlyList<ConversationSummary> list = await _chatService.ListConversationsAsync();
            Conversations.Clear();
            foreach (ConversationSummary conversation in list)
                Conversations.Add(conversation);
            StatusMessage = list.Count == 0 ? "No conversations yet. Search for someone above." : string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Couldn't load your chats.";
        }
    }

    [RelayCommand]
    private async Task Search()
    {
        SearchResults.Clear();
        string query = SearchText.Trim();
        if (query.Length == 0)
            return;

        try
        {
            IReadOnlyList<UserSummary> users = await _chatService.SearchUsersAsync(query);
            foreach (UserSummary user in users)
                SearchResults.Add(user);
            StatusMessage = users.Count == 0 ? "No users found." : string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"SEARCH ERROR: {ex}");
            StatusMessage = $"Search failed: {ex.Message}";
        }
    }

    partial void OnSelectedUserChanged(UserSummary? value)
    {
        if (value is not null)
            _ = OpenUserAsync(value);
    }

    partial void OnSelectedConversationChanged(ConversationSummary? value)
    {
        if (value is not null)
            _onOpenChat(value);
    }

    private async Task OpenUserAsync(UserSummary user)
    {
        try
        {
            ConversationSummary conversation = await _chatService.OpenConversationAsync(user.UserId);
            _onOpenChat(conversation);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Couldn't open the chat.";
        }
    }
}
using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;
using uchat.Services;

namespace uchat.ViewModels;

public partial class ChatListViewModel : ViewModelBase, IRefreshable
{
    private readonly IChatService _chatService;
    private readonly Action<ConversationSummary> _onOpenChat;
    private readonly Action _onNewGroup;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private UserSummary? _selectedUser;
    [ObservableProperty] private ConversationSummary? _selectedConversation;

    public ObservableCollection<UserSummary> SearchResults { get; } = new();
    public ObservableCollection<ConversationSummary> Conversations { get; } = new();

    public ChatListViewModel(IChatService chatService, Action<ConversationSummary> onOpenChat,
        Action onNewGroup)
    {
        _chatService = chatService;
        _onOpenChat = onOpenChat;
        _onNewGroup = onNewGroup;
        _chatService.ConversationAdded += OnConversationAdded;
        _ = LoadConversationsAsync();
    }

    public Task RefreshAsync() => LoadConversationsAsync();

    private async Task LoadConversationsAsync()
    {
        try
        {
            IReadOnlyList<ConversationSummary> list = await _chatService.ListConversationsAsync();
            Conversations.Clear();
            foreach (ConversationSummary conversation in list)
                Conversations.Add(conversation);
            StatusMessage = list.Count == 0
                ? "No conversations yet. Search for someone above or create a group."
                : string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Couldn't load your chats.";
        }
    }

    [RelayCommand]
    private void NewGroup() => _onNewGroup();

    // Someone added us to a group while this list is open.
    private void OnConversationAdded(object? sender, ConversationSummary conversation) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (Conversations.Any(c => c.ConversationId == conversation.ConversationId))
                return;
            Conversations.Insert(0, conversation);
            StatusMessage = string.Empty;
        });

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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _chatService.ConversationAdded -= OnConversationAdded;
        base.Dispose(disposing);
    }
}
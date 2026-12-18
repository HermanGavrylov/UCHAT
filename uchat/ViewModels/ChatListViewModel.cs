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
    [ObservableProperty] private string _errorMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoading = true;

    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private bool _hasSearchResults;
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

    public bool IsEmpty => !IsLoading && Conversations.Count == 0;

    public Task RefreshAsync() => LoadConversationsAsync();

    private async Task LoadConversationsAsync()
    {
        IsLoading = Conversations.Count == 0;
        try
        {
            IReadOnlyList<ConversationSummary> list = await _chatService.ListConversationsAsync();
            Conversations.Clear();
            foreach (ConversationSummary conversation in list)
                Conversations.Add(conversation);
            ErrorMessage = string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorMessage = FriendlyError.For(ex, "load your chats");
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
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
            OnPropertyChanged(nameof(IsEmpty));
        });

    [RelayCommand]
    private async Task Search()
    {
        SearchResults.Clear();
        HasSearchResults = false;
        StatusMessage = string.Empty;
        ErrorMessage = string.Empty;

        string query = SearchText.Trim();
        if (query.Length == 0)
        {
            StatusMessage = "Type a name to search.";
            return;
        }

        IsSearching = true;
        StatusMessage = "Searching...";
        try
        {
            IReadOnlyList<UserSummary> users = await _chatService.SearchUsersAsync(query);
            foreach (UserSummary user in users)
                SearchResults.Add(user);
            HasSearchResults = users.Count > 0;
            StatusMessage = users.Count == 0 ? $"Nobody matches \"{query}\"." : string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = string.Empty;
            ErrorMessage = FriendlyError.For(ex, "search");
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
        SearchResults.Clear();
        HasSearchResults = false;
        StatusMessage = string.Empty;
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
            ErrorMessage = FriendlyError.For(ex, "open the chat");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _chatService.ConversationAdded -= OnConversationAdded;
        base.Dispose(disposing);
    }
}
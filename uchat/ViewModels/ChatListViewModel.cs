
using System.Collections.ObjectModel;
using System.Collections.Specialized;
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
    private readonly Action _onOpenSettings;

    private int _searchRequestId;
    private int _loadRequestId;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _chatStatusMessage = string.Empty;
    [ObservableProperty] private string _searchStatusMessage = string.Empty;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private bool _isOpeningChat;
    [ObservableProperty] private bool _hasSearched;

    [ObservableProperty] private UserSummary? _selectedUser;
    [ObservableProperty] private ConversationSummary? _selectedConversation;

    public ObservableCollection<UserSummary> SearchResults { get; } = new();
    public ObservableCollection<ConversationSummary> Conversations { get; } = new();

    public string Username { get; }

    public string UserInitial =>
        string.IsNullOrWhiteSpace(Username) ? "?" : Username[..1].ToUpperInvariant();

    public bool HasConversations => Conversations.Count > 0;
    public bool ShowNoConversations => !IsLoading && !HasConversations;
    public bool HasSearchResults => SearchResults.Count > 0;

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowNoConversations));
    }

    public bool ShowNoSearchResults =>
        HasSearched &&
        !IsSearching &&
        !HasSearchResults &&
        string.IsNullOrEmpty(SearchStatusMessage);

    public ChatListViewModel(
        IChatService chatService,
        Action<ConversationSummary> onOpenChat,
        Action onNewGroup,
        string username,
        Action onOpenSettings)
    {
        Username = username;
        _onOpenSettings = onOpenSettings;
        _chatService = chatService;
        _onOpenChat = onOpenChat;
        _onNewGroup = onNewGroup;

        _chatService.ConversationAdded += OnConversationAdded;
        _chatService.MessageReceived += OnMessageReceived;

        Conversations.CollectionChanged += OnConversationsChanged;
        SearchResults.CollectionChanged += OnSearchResultsChanged;

        _ = LoadConversationsAsync();
    }

    public Task RefreshAsync() => LoadConversationsAsync();

    private async Task LoadConversationsAsync()
    {
        int requestId = ++_loadRequestId;

        IsLoading = true;
        ChatStatusMessage = string.Empty;

        try
        {
            IReadOnlyList<ConversationSummary> list =
                await _chatService.ListConversationsAsync();

            if (requestId != _loadRequestId)
                return;

            Conversations.Clear();

            foreach (ConversationSummary conversation in list)
                Conversations.Add(conversation);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"LOAD CONVERSATIONS ERROR: {ex}");

            if (requestId == _loadRequestId)
                ChatStatusMessage = FriendlyError.For(ex, "load your chats");
        }
        finally
        {
            if (requestId == _loadRequestId)
                IsLoading = false;
        }
    }

    [RelayCommand]
    private void NewGroup() => _onNewGroup();

    [RelayCommand]
    private void OpenSettings() => _onOpenSettings();

    private void OnConversationAdded(object? sender, ConversationSummary conversation) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (Conversations.All(c => c.ConversationId != conversation.ConversationId))
                Conversations.Insert(0, conversation);
        });

    // The server only pushes messages written by other people, so each one
    // is a new unread message for a chat in this list
    private void OnMessageReceived(object? sender, ChatMessage message) =>
        Dispatcher.UIThread.Post(() =>
        {
            int index = -1;

            for (int i = 0; i < Conversations.Count; i++)
            {
                if (Conversations[i].ConversationId == message.ConversationId)
                {
                    index = i;
                    break;
                }
            }

            // A chat we don't have yet (someone wrote to us first), or the list
            // is still loading and may or may not count this message: ask the server
            if (index < 0 || IsLoading)
            {
                _ = LoadConversationsAsync();
                return;
            }

            ConversationSummary conversation = Conversations[index];
            Conversations[index] = conversation with
            {
                UnreadCount = conversation.UnreadCount + 1
            };
        });

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task Search()
    {
        string query = SearchText.Trim();

        if (query.Length == 0)
        {
            SearchResults.Clear();
            SearchStatusMessage = string.Empty;
            HasSearched = false;
            OnPropertyChanged(nameof(ShowNoSearchResults));
            return;
        }

        int requestId = ++_searchRequestId;

        SearchResults.Clear();
        SearchStatusMessage = string.Empty;
        HasSearched = false;
        IsSearching = true;

        try
        {
            IReadOnlyList<UserSummary> users =
                await _chatService.SearchUsersAsync(query);

            if (requestId != _searchRequestId)
                return;

            foreach (UserSummary user in users)
                SearchResults.Add(user);

            HasSearched = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"SEARCH ERROR: {ex}");

            if (requestId == _searchRequestId)
                SearchStatusMessage = FriendlyError.For(ex, "search");
        }
        finally
        {
            if (requestId == _searchRequestId)
                IsSearching = false;

            OnPropertyChanged(nameof(ShowNoSearchResults));
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        ++_searchRequestId;
        SearchResults.Clear();
        SearchStatusMessage = string.Empty;
        HasSearched = false;
        IsSearching = false;

        OnPropertyChanged(nameof(ShowNoSearchResults));
    }

    partial void OnSelectedUserChanged(UserSummary? value)
    {
        if (value is null)
            return;

        SelectedUser = null;
        _ = OpenUserAsync(value);
    }

    partial void OnSelectedConversationChanged(ConversationSummary? value)
    {
        if (value is null)
            return;

        SelectedConversation = null;
        _onOpenChat(value);
    }

    private async Task OpenUserAsync(UserSummary user)
    {
        if (IsOpeningChat)
            return;

        IsOpeningChat = true;
        SearchStatusMessage = string.Empty;

        try
        {
            ConversationSummary conversation =
                await _chatService.OpenConversationAsync(user.UserId);

            _onOpenChat(conversation);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"OPEN CHAT ERROR: {ex}");
            SearchStatusMessage = FriendlyError.For(ex, "open this chat");
        }
        finally
        {
            IsOpeningChat = false;
        }
    }

    private void OnConversationsChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasConversations));
        OnPropertyChanged(nameof(ShowNoConversations));
    }

    private void OnSearchResultsChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasSearchResults));
        OnPropertyChanged(nameof(ShowNoSearchResults));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _chatService.ConversationAdded -= OnConversationAdded;
            _chatService.MessageReceived -= OnMessageReceived;
            Conversations.CollectionChanged -= OnConversationsChanged;
            SearchResults.CollectionChanged -= OnSearchResultsChanged;
        }

        base.Dispose(disposing);
    }
}
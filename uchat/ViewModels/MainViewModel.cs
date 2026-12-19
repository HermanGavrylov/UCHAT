using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using uchat.Services;
using uchat.Models;
using uchat.Themes;

namespace uchat.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private static readonly TimeSpan ToastDuration = TimeSpan.FromSeconds(4);

    private readonly IAuthenticationService _authService;

    private readonly Func<AuthenticatedUser, IChatService> _chatServiceFactory;

    private readonly ReconnectService _reconnectService;

    private readonly IFileService _fileService;

    private readonly ImageCache _imageCache;

    private readonly DispatcherTimer _toastTimer;

    private readonly Dictionary<long, ConversationSummary> _knownConversations = new();

    private string _connectionStatus = string.Empty;

    private ViewModelBase? _currentViewModel;

    private AuthenticatedUser? _currentUser;

    private IChatService? _chatService;

    private string _toastTitle = string.Empty;

    private string _toastText = string.Empty;

    private bool _isToastVisible;

    private ConversationSummary? _toastConversation;

    public ViewModelBase? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public string ConnectionStatus
    {
        get => _connectionStatus;
        private set => SetProperty(ref _connectionStatus, value);
    }

    public string ToastTitle
    {
        get => _toastTitle;
        private set => SetProperty(ref _toastTitle, value);
    }

    public string ToastText
    {
        get => _toastText;
        private set => SetProperty(ref _toastText, value);
    }

    public bool IsToastVisible
    {
        get => _isToastVisible;
        private set => SetProperty(ref _isToastVisible, value);
    }

    public MainViewModel(
        IAuthenticationService authService,
        Func<AuthenticatedUser, IChatService> chatServiceFactory,
        ReconnectService reconnectService,
        IFileService fileService)
    {
        _authService = authService;
        _chatServiceFactory = chatServiceFactory;
        _reconnectService = reconnectService;
        _fileService = fileService;
        _imageCache = new ImageCache(fileService);
        _reconnectService.StatusChanged += OnConnectionStatusChanged;
        _reconnectService.Reconnected += OnReconnected;

        _toastTimer = new DispatcherTimer { Interval = ToastDuration };
        _toastTimer.Tick += OnToastTimerTick;

        ShowLogin();
    }

    private void NavigateTo(ViewModelBase viewModel)
    {
        var previousViewModel = CurrentViewModel;

        CurrentViewModel = viewModel;

        previousViewModel?.Dispose();
    }

    private void ShowLogin()
    {
        NavigateTo(new LoginViewModel(
            _authService,
            OnSignedIn,
            ShowRegister));
    }

    private void ShowRegister()
    {
        NavigateTo(new RegisterViewModel(
            _authService,
            ShowLogin));
    }

    private void OnSignedIn(AuthenticatedUser user)
    {
        ThemeManager.Apply(ThemeManager.Find(user.Theme) ?? AppThemes.All[0]);
        ShowChatList(user);
    }

    private void ShowChatList(AuthenticatedUser user)
    {
        _currentUser = user;

        if (_chatService is null)
        {
            _chatService = _chatServiceFactory(user);
            _chatService.MessageReceived += OnAnyMessageReceived;
            _chatService.ConversationAdded += OnConversationAdded;
        }

        _reconnectService.Enable();
        NavigateTo(new ChatListViewModel(
            _chatService,
            ShowChatWindow,
            ShowCreateGroup,
            user.Username,
            ShowSettings));
    }

    private void ShowSettings()
    {
        HideToast();

        NavigateTo(new SettingsViewModel(
            _authService,
            _currentUser!,
            onUserChanged: user => _currentUser = user,
            onBack: () => ShowChatList(_currentUser!)));
    }

    private void ShowChatWindow(ConversationSummary conversation)
    {
        conversation = conversation with { UnreadCount = 0 };
        _knownConversations[conversation.ConversationId] = conversation;
        HideToast();

        _ = MarkReadAsync(conversation.ConversationId);

        NavigateTo(new ChatWindowViewModel(
            _chatService!,
            _fileService,
            _imageCache,
            conversation,
            _currentUser!,
            () => _ = BackToChatListAsync(conversation.ConversationId),
            () => ShowAddMembers(conversation)));
    }

    private async Task BackToChatListAsync(long conversationId)
    {
        await MarkReadAsync(conversationId);

        if (_currentUser is not null)
            ShowChatList(_currentUser);
    }

    private async Task MarkReadAsync(long conversationId)
    {
        try
        {
            await _chatService!.MarkReadAsync(conversationId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"MARK READ ERROR: {ex}");
        }
    }

    private void ShowCreateGroup()
    {
        NavigateTo(new CreateGroupViewModel(
            _chatService!,
            existingGroup: null,
            onDone: ShowChatWindow,
            onCancel: () => ShowChatList(_currentUser!)));
    }

    private void ShowAddMembers(ConversationSummary group)
    {
        NavigateTo(new CreateGroupViewModel(
            _chatService!,
            existingGroup: group,
            onDone: ShowChatWindow,
            onCancel: () => ShowChatWindow(group)));
    }

    private void OnAnyMessageReceived(object? sender, ChatMessage message) =>
        Dispatcher.UIThread.Post(() => _ = ShowMessageToastAsync(message));

    private void OnConversationAdded(object? sender, ConversationSummary conversation) =>
        Dispatcher.UIThread.Post(() =>
        {
            _knownConversations[conversation.ConversationId] = conversation;
            ShowToast(conversation, "New group", $"You were added to {conversation.Title}");
        });

    private async Task ShowMessageToastAsync(ChatMessage message)
    {

        if (CurrentViewModel is ChatWindowViewModel chat &&
            chat.ConversationId == message.ConversationId)
        {
            await MarkReadAsync(message.ConversationId);
            return;
        }

        try
        {
            ConversationSummary? conversation = await FindConversationAsync(message.ConversationId);
            if (conversation is null)
                return;

            string title = conversation.Title;

            if (conversation.IsGroup)
            {
                GroupMembers members = await _chatService!.ListMembersAsync(conversation.ConversationId);
                string sender = members.Members
                    .FirstOrDefault(m => m.UserId == message.SenderId)?.Username ?? "Someone";
                title = $"{sender} in {conversation.Title}";
            }

            ShowToast(conversation, title, MessagePreview.For(message.Text));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private async Task<ConversationSummary?> FindConversationAsync(long conversationId)
    {
        if (_knownConversations.TryGetValue(conversationId, out ConversationSummary? known))
            return known;

        foreach (ConversationSummary conversation in await _chatService!.ListConversationsAsync())
            _knownConversations[conversation.ConversationId] = conversation;

        return _knownConversations.GetValueOrDefault(conversationId);
    }

    private void ShowToast(ConversationSummary conversation, string title, string text)
    {
        const int MaxLength = 80;

        _toastConversation = conversation;
        ToastTitle = title;
        ToastText = text.Length > MaxLength ? text[..MaxLength] + "..." : text;
        IsToastVisible = true;

        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        IsToastVisible = false;
        _toastConversation = null;
    }

    private void OnToastTimerTick(object? sender, EventArgs e) => HideToast();

    [RelayCommand]
    private void OpenToast()
    {
        if (_toastConversation is { } conversation && _currentUser is not null)
            ShowChatWindow(conversation);
    }

    [RelayCommand]
    private void CloseToast() => HideToast();

    private void OnConnectionStatusChanged(object? sender, string status) =>
        Dispatcher.UIThread.Post(() => ConnectionStatus = status);

    private void OnReconnected(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => (CurrentViewModel as IRefreshable)?.RefreshAsync());

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _reconnectService.StatusChanged -= OnConnectionStatusChanged;
            _reconnectService.Reconnected -= OnReconnected;
            _toastTimer.Stop();
            _toastTimer.Tick -= OnToastTimerTick;
            CurrentViewModel?.Dispose();
            CurrentViewModel = null;

            if (_chatService is not null)
            {
                _chatService.MessageReceived -= OnAnyMessageReceived;
                _chatService.ConversationAdded -= OnConversationAdded;
                (_chatService as IDisposable)?.Dispose();
            }

            _imageCache.Dispose();
        }

        base.Dispose(disposing);
    }
}
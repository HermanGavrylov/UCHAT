using Avalonia.Threading;
using uchat.Services;
using uchat.Models;

namespace uchat.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authService;

    private readonly Func<AuthenticatedUser, IChatService> _chatServiceFactory;

    private readonly ReconnectService _reconnectService;

    private string _connectionStatus = string.Empty;

    private ViewModelBase? _currentViewModel;

    private AuthenticatedUser? _currentUser;

    private IChatService? _chatService;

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

    public MainViewModel(
        IAuthenticationService authService,
        Func<AuthenticatedUser, IChatService> chatServiceFactory,
        ReconnectService reconnectService)
    {
        _authService = authService;
        _chatServiceFactory = chatServiceFactory;
        _reconnectService = reconnectService;
        _reconnectService.StatusChanged += OnConnectionStatusChanged;
        _reconnectService.Reconnected += OnReconnected;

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
            ShowChatList,
            ShowRegister));
    }

    private void ShowRegister()
    {
        NavigateTo(new RegisterViewModel(
            _authService,
            ShowLogin));
    }

    private void ShowChatList(AuthenticatedUser user)
    {
        _currentUser = user;
        _chatService ??= _chatServiceFactory(user);
        _reconnectService.Enable();
        NavigateTo(new ChatListViewModel(_chatService, ShowChatWindow));
    }

    private void ShowChatWindow(ConversationSummary conversation)
    {
        NavigateTo(new ChatWindowViewModel(
    _chatService!,
    conversation,
    _currentUser!,
    () => ShowChatList(_currentUser!)));
    }

    private void OnConnectionStatusChanged(object? sender, string status) =>
        Dispatcher.UIThread.Post(() => ConnectionStatus = status);

    // Only the screen that is open reloads; the others load fresh when you navigate to them.
    private void OnReconnected(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => (CurrentViewModel as IRefreshable)?.RefreshAsync());

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _reconnectService.StatusChanged -= OnConnectionStatusChanged;
            _reconnectService.Reconnected -= OnReconnected;
            CurrentViewModel?.Dispose();
            CurrentViewModel = null;
            (_chatService as IDisposable)?.Dispose();
        }

        base.Dispose(disposing);
    }
}

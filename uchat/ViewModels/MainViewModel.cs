using uchat.Services;
using uchat.Models;

namespace uchat.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authService;

    private readonly Func<AuthenticatedUser, IChatService> _chatServiceFactory;

    private ViewModelBase? _currentViewModel;

    private AuthenticatedUser? _currentUser;

    private IChatService? _chatService;

    public ViewModelBase? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public MainViewModel(IAuthenticationService authService, Func<AuthenticatedUser, IChatService> chatServiceFactory)
    {
        _authService = authService;
        _chatServiceFactory = chatServiceFactory;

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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CurrentViewModel?.Dispose();
            CurrentViewModel = null;
            (_chatService as IDisposable)?.Dispose();
        }

        base.Dispose(disposing);
    }
}

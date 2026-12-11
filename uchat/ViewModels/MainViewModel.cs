using uchat.Services;
using uchat.Models;

namespace uchat.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authService;

    private ViewModelBase? _currentViewModel;

    private AuthenticatedUser? _currentUser;

    private IChatService? _chatService;

    public ViewModelBase? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public MainViewModel(IAuthenticationService authService)
    {
        _authService = authService;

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
        _chatService ??= new FakeChatService(user);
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
        }

        base.Dispose(disposing);
    }
}

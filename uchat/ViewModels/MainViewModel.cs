
using uchat.Services;

namespace uchat.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authService;

    private ViewModelBase? _currentViewModel;

    public ViewModelBase? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public MainViewModel()
    {
        _authService = new FakeAuthenticationService();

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

    private void ShowChatList()
    {
        NavigateTo(new ChatListViewModel(ShowChatWindow));
    }

    private void ShowChatWindow()
    {
        NavigateTo(new ChatWindowViewModel(ShowChatList));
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

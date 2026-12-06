
namespace uchat.ViewModels;

public class MainViewModel : ViewModelBase
{
    private ViewModelBase? _currentViewModel;

    public ViewModelBase? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public MainViewModel()
    {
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
            ShowChatList,
            ShowRegister));
    }

    private void ShowRegister()
    {
        NavigateTo(new RegisterViewModel(ShowLogin));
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

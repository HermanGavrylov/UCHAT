using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Services;
using uchat.Themes;

namespace uchat.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private const int MinUsernameLength = 3;
    private const int MaxUsernameLength = 32;
    private const int MinPasswordLength = 6;

    private readonly IAuthenticationService _authService;
    private readonly Action<AuthenticatedUser> _onUserChanged;
    private readonly Action _onBack;

    private AuthenticatedUser _user;

    [ObservableProperty] private string _newUsername;
    [ObservableProperty] private string _themeMessage = string.Empty;
    [ObservableProperty] private string _usernameMessage = string.Empty;
    [ObservableProperty] private bool _isUsernameError;
    [ObservableProperty] private bool _isSavingUsername;

    [ObservableProperty] private string _currentPassword = string.Empty;
    [ObservableProperty] private string _newPassword = string.Empty;
    [ObservableProperty] private string _confirmPassword = string.Empty;
    [ObservableProperty] private string _passwordMessage = string.Empty;
    [ObservableProperty] private bool _isPasswordError;
    [ObservableProperty] private bool _isSavingPassword;

    public SettingsViewModel(
        IAuthenticationService authService,
        AuthenticatedUser user,
        Action<AuthenticatedUser> onUserChanged,
        Action onBack)
    {
        _authService = authService;
        _user = user;
        _onUserChanged = onUserChanged;
        _onBack = onBack;
        _newUsername = user.Username;

        Themes = AppThemes.All.Select(t => new ThemeOption(t)).ToList();
        MarkSelected(ThemeManager.Current);
    }

    public IReadOnlyList<ThemeOption> Themes { get; }

    public string Username => _user.Username;

    public string UserInitial =>
        string.IsNullOrWhiteSpace(Username) ? "?" : Username[..1].ToUpperInvariant();

    public bool HasThemeMessage => ThemeMessage.Length > 0;
    public bool HasUsernameMessage => UsernameMessage.Length > 0;
    public bool HasPasswordMessage => PasswordMessage.Length > 0;

    partial void OnThemeMessageChanged(string value) => OnPropertyChanged(nameof(HasThemeMessage));
    partial void OnUsernameMessageChanged(string value) => OnPropertyChanged(nameof(HasUsernameMessage));
    partial void OnPasswordMessageChanged(string value) => OnPropertyChanged(nameof(HasPasswordMessage));

    [RelayCommand]
    private void Back() => _onBack();

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SelectTheme(ThemeOption option)
    {
        ThemeManager.Apply(option.Theme);
        MarkSelected(option.Theme);
        ThemeMessage = string.Empty;

        _user = _user with { Theme = option.Theme.Name };
        _onUserChanged(_user);

        try
        {
            if (!await _authService.SaveThemeAsync(option.Theme.Name))
                ThemeMessage = "Couldn't save the theme to your account. It's only used here for now.";
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ThemeMessage = "Couldn't save the theme to your account. It's only used here for now.";
        }
    }

    private void MarkSelected(AppTheme theme)
    {
        foreach (ThemeOption option in Themes)
            option.IsSelected = option.Theme == theme;
    }

    [RelayCommand]
    private async Task SaveUsername()
    {
        if (IsSavingUsername)
            return;

        string name = NewUsername.Trim();

        string? problem =
            name.Length < MinUsernameLength ? $"Use at least {MinUsernameLength} characters." :
            name.Length > MaxUsernameLength ? $"Use at most {MaxUsernameLength} characters." :
            name.Any(char.IsWhiteSpace) ? "A username can't contain spaces." :
            name == Username ? "That's already your username." :
            null;

        if (problem is not null)
        {
            ShowUsernameMessage(problem, isError: true);
            return;
        }

        IsSavingUsername = true;
        UsernameMessage = string.Empty;

        try
        {
            AuthenticationResult result = await _authService.ChangeUsernameAsync(name);

            if (!result.Success || result.User is null)
            {
                ShowUsernameMessage(result.Error == AuthenticationError.UsernameTaken
                    ? "This username is already taken."
                    : AuthenticationErrorText.For(result.Error), isError: true);
                return;
            }

            _user = result.User with { Theme = _user.Theme };
            NewUsername = _user.Username;
            OnPropertyChanged(nameof(Username));
            OnPropertyChanged(nameof(UserInitial));
            _onUserChanged(_user);
            ShowUsernameMessage("Username changed.", isError: false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ShowUsernameMessage(FriendlyError.For(ex, "change your username"), isError: true);
        }
        finally
        {
            IsSavingUsername = false;
        }
    }

    [RelayCommand]
    private async Task ChangePassword()
    {
        if (IsSavingPassword)
            return;

        string? problem =
            CurrentPassword.Length == 0 ? "Enter your current password." :
            NewPassword.Length < MinPasswordLength ? $"The new password needs at least {MinPasswordLength} characters." :
            NewPassword != ConfirmPassword ? "The new passwords don't match." :
            NewPassword == CurrentPassword ? "The new password is the same as the current one." :
            null;

        if (problem is not null)
        {
            ShowPasswordMessage(problem, isError: true);
            return;
        }

        IsSavingPassword = true;
        PasswordMessage = string.Empty;

        try
        {
            AuthenticationResult result =
                await _authService.ChangePasswordAsync(CurrentPassword, NewPassword);

            if (!result.Success)
            {
                ShowPasswordMessage(result.Error == AuthenticationError.InvalidCredentials
                    ? "Your current password is wrong."
                    : AuthenticationErrorText.For(result.Error), isError: true);
                return;
            }

            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            ConfirmPassword = string.Empty;
            ShowPasswordMessage("Password changed.", isError: false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ShowPasswordMessage(FriendlyError.For(ex, "change your password"), isError: true);
        }
        finally
        {
            IsSavingPassword = false;
        }
    }

    private void ShowUsernameMessage(string text, bool isError)
    {
        IsUsernameError = isError;
        UsernameMessage = text;
    }

    private void ShowPasswordMessage(string text, bool isError)
    {
        IsPasswordError = isError;
        PasswordMessage = text;
    }
}
namespace uchat.Services;

public interface IAuthenticationService
{
    Task<AuthenticationResult> LoginAsync(
        string username,
        string password);

    Task<AuthenticationResult> RegisterAsync(
        string username,
        string password);

    Task<AuthenticationResult> ReauthenticateAsync();

    Task<AuthenticationResult> ChangeUsernameAsync(string newUsername);

    Task<AuthenticationResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword);

    Task<bool> SaveThemeAsync(string themeName);
}
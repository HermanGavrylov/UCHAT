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
}
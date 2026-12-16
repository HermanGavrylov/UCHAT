namespace uchat.Services;

public interface IAuthenticationService
{
    Task<AuthenticationResult> LoginAsync(
        string username,
        string password);

    Task<AuthenticationResult> RegisterAsync(
        string username,
        string password);

    /// <summary>Connects again and logs in with the last username and password that worked.</summary>
    Task<AuthenticationResult> ReauthenticateAsync();
}

namespace uchat.Services;

public class FakeAuthenticationService : IAuthenticationService
{
    private readonly Dictionary<string, string> _users =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["demo"] = "password123"
        };

    public async Task<AuthenticationResult> LoginAsync(string username, string password)
    {
        await SimulateNetworkAsync();

        if (IsOfflineTestUser(username))
            return AuthenticationResult.Failed(AuthenticationError.ServerUnavailable);

        if (!_users.TryGetValue(username, out var storedPassword) || storedPassword != password)
            return AuthenticationResult.Failed(AuthenticationError.InvalidCredentials);

        return AuthenticationResult.Successful();
    }

    public async Task<AuthenticationResult> RegisterAsync(string username, string password)
    {
        await SimulateNetworkAsync();

        if (IsOfflineTestUser(username))
            return AuthenticationResult.Failed(AuthenticationError.ServerUnavailable);

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return AuthenticationResult.Failed(AuthenticationError.ValidationFailed);

        if (!_users.TryAdd(username, password))
            return AuthenticationResult.Failed(AuthenticationError.UsernameTaken);

        return AuthenticationResult.Successful();
    }

    private static Task SimulateNetworkAsync() => Task.Delay(600);

    private static bool IsOfflineTestUser(string username) =>
        username.Equals("offline", StringComparison.OrdinalIgnoreCase);
}
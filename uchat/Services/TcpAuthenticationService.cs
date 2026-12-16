
using System.Text.Json;
using Uchat.Shared.Protocol;

namespace uchat.Services;

public sealed class TcpAuthenticationService : IAuthenticationService
{
    private const string LoginType = "login";
    private const string RegisterType = "register";
    private const string OkType = "ok";
    private const string ErrorType = "error";

    private readonly IClientConnectionService _connection;

    // Kept in memory only, so a dropped connection can log in again without asking the user.
    private (string Username, string Password)? _lastCredentials;

    public TcpAuthenticationService(IClientConnectionService connection) =>
        _connection = connection;

    public Task<AuthenticationResult> LoginAsync(
        string username,
        string password) =>
        SendAsync(LoginType, username, password);

    public Task<AuthenticationResult> RegisterAsync(
        string username,
        string password) =>
        SendAsync(RegisterType, username, password);

    public Task<AuthenticationResult> ReauthenticateAsync() =>
        _lastCredentials is { } credentials
            ? SendAsync(LoginType, credentials.Username, credentials.Password)
            : Task.FromResult(AuthenticationResult.Failed(AuthenticationError.Unknown));

    private async Task<AuthenticationResult> SendAsync(
        string type,
        string username,
        string password)
    {
        try
        {
            await _connection.ConnectAsync();

            Envelope response = await _connection.SendRequestAsync(
                type,
                new { username, password });

            AuthenticationResult result = response.Type switch
            {
                OkType => HandleSuccess(response, username),
                ErrorType => AuthenticationResult.Failed(MapError(response)),
                _ => AuthenticationResult.Failed(AuthenticationError.Unknown)
            };

            if (result.Success)
                _lastCredentials = (username, password);

            return result;
        }
        catch (ConnectionException)
        {
            return AuthenticationResult.Failed(
                AuthenticationError.ServerUnavailable);
        }
    }

    private static AuthenticationResult HandleSuccess(
        Envelope response,
        string username)
    {
        if (response.Payload is not
            { ValueKind: JsonValueKind.Object } payload ||
            !payload.TryGetProperty(
                "userId",
                out JsonElement idElement) ||
            !idElement.TryGetInt64(out long userId))
        {
            return AuthenticationResult.Failed(
                AuthenticationError.Unknown);
        }

        return AuthenticationResult.Successful(
            new AuthenticatedUser(userId, username.Trim()));
    }

    private static AuthenticationError MapError(Envelope response)
    {
        string? code = null;

        if (response.Payload is
            { ValueKind: JsonValueKind.Object } payload &&
            payload.TryGetProperty(
                "code",
                out JsonElement value) &&
            value.ValueKind == JsonValueKind.String)
        {
            code = value.GetString();
        }

        return code switch
        {
            "invalid_credentials" =>
                AuthenticationError.InvalidCredentials,

            "username_taken" =>
                AuthenticationError.UsernameTaken,

            "bad_request" =>
                AuthenticationError.ValidationFailed,

            _ => AuthenticationError.Unknown
        };
    }
}

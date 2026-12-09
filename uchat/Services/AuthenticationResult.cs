
namespace uchat.Services;

public enum AuthenticationError
{
    None,
    InvalidCredentials,
    UsernameTaken,
    ValidationFailed,
    ServerUnavailable,
    Unknown
}

public record AuthenticationResult(
    bool Success,
    AuthenticationError Error,
    AuthenticatedUser? User = null)
{
    public static AuthenticationResult Successful(AuthenticatedUser user) =>
        new(true, AuthenticationError.None, user);

    public static AuthenticationResult Failed(AuthenticationError error) =>
        new(false, error);
}
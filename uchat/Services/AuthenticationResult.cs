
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

public record AuthenticationResult(bool Success, AuthenticationError Error)
{
    public static AuthenticationResult Successful() =>
        new(true, AuthenticationError.None);

    public static AuthenticationResult Failed(AuthenticationError error) =>
        new(false, error);
}
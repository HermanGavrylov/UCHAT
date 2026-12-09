namespace uchat.Services;

public static class AuthenticationErrorText
{
    public static string For(AuthenticationError error) => error switch
    {
        AuthenticationError.InvalidCredentials => "Incorrect username or password.",
        AuthenticationError.UsernameTaken      => "This username is already taken.",
        AuthenticationError.ValidationFailed   => "Please check the entered data.",
        AuthenticationError.ServerUnavailable  => "Can't reach the server. Check your connection and try again.",
        _                                      => "Something went wrong. Please try again."
    };
}
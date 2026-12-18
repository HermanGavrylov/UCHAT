namespace uchat.Services;

public static class FriendlyError
{
    public static string For(Exception ex, string action)
    {
        if (ex is ConnectionException or IOException or TimeoutException)
            return $"Couldn't {action}: no connection to the server. Reconnecting...";

        string details = ex.Message;

        if (details.Contains("unauthorized", StringComparison.Ordinal))
            return $"Couldn't {action}: you're not allowed to do that.";
        if (details.Contains("message_not_found", StringComparison.Ordinal) ||
            details.Contains("file_not_found", StringComparison.Ordinal) ||
            details.Contains("not_found", StringComparison.Ordinal))
            return $"Couldn't {action}: it no longer exists.";
        if (details.Contains("message_already_deleted", StringComparison.Ordinal))
            return $"Couldn't {action}: the message was already deleted.";
        if (details.Contains("bad_request", StringComparison.Ordinal))
            return $"Couldn't {action}: the server didn't accept it.";

        return $"Couldn't {action}. Please try again.";
    }
}

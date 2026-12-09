using System.Diagnostics.CodeAnalysis;

namespace uchat.Services;

public sealed record ServerEndpoint(string Host, int Port)
{
    public static bool TryParse(string[]? args, [NotNullWhen(true)] out ServerEndpoint? endpoint)
    {
        endpoint = null;
        if (args is not { Length: 2 } ||
            string.IsNullOrWhiteSpace(args[0]) ||
            !int.TryParse(args[1], out int port) ||
            port is < 1 or > 65535)
            return false;

        endpoint = new ServerEndpoint(args[0], port);
        return true;
    }
}
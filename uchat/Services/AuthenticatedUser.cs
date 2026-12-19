namespace uchat.Services;

public sealed record AuthenticatedUser(long UserId, string Username, string? Theme = null);
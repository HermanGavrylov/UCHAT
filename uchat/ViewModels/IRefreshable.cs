namespace uchat.ViewModels;

/// <summary>A screen that reloads what it missed after the connection comes back.</summary>
public interface IRefreshable
{
    Task RefreshAsync();
}

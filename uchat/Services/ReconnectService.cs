namespace uchat.Services;

/// <summary>
/// After login, watches the connection. When it drops, retries with back-off
/// (1, 2, 4, 8, 16, then every 30 s), logs in again and raises <see cref="Reconnected"/>.
/// </summary>
public sealed class ReconnectService : IDisposable
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    private readonly IClientConnectionService _connection;
    private readonly IAuthenticationService _authService;
    private readonly CancellationTokenSource _lifetime = new();
    private int _enabled;
    private int _running;
    private int _disposed;

    public ReconnectService(IClientConnectionService connection, IAuthenticationService authService)
    {
        _connection = connection;
        _authService = authService;
        _connection.StateChanged += OnStateChanged;
    }

    /// <summary>Banner text while reconnecting; empty once connected again. Raised on a background thread.</summary>
    public event EventHandler<string>? StatusChanged;

    /// <summary>Raised after the client is connected and logged in again. Raised on a background thread.</summary>
    public event EventHandler? Reconnected;

    /// <summary>Call after a successful login. Before that a lost connection is not retried.</summary>
    public void Enable() => Interlocked.Exchange(ref _enabled, 1);

    private void OnStateChanged(object? sender, ConnectionState state)
    {
        if (state == ConnectionState.Disconnected)
            TryStart();
    }

    private void TryStart()
    {
        if (Volatile.Read(ref _enabled) == 0 || Volatile.Read(ref _disposed) == 1)
            return;
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            return;

        _ = RunAsync(_lifetime.Token);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                TimeSpan delay = DelayFor(attempt);
                StatusChanged?.Invoke(this,
                    $"Connection lost. Reconnecting in {delay.TotalSeconds:0} s (attempt {attempt})...");
                // A little jitter so many clients don't all hit a restarted server at the same moment.
                await Task.Delay(delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 500)), ct);

                StatusChanged?.Invoke(this, "Reconnecting...");
                AuthenticationResult result = await _authService.ReauthenticateAsync();
                ct.ThrowIfCancellationRequested();

                if (result.Success)
                    break;

                if (result.Error != AuthenticationError.ServerUnavailable)
                {
                    StatusChanged?.Invoke(this, "Couldn't log back in. Please restart uchat.");
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            return;
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }

        StatusChanged?.Invoke(this, string.Empty);
        Reconnected?.Invoke(this, EventArgs.Empty);

        // The connection may have dropped again while _running was still set.
        if (_connection.State == ConnectionState.Disconnected)
            TryStart();
    }

    private static TimeSpan DelayFor(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(MaxDelay.TotalSeconds, Math.Pow(2, attempt - 1)));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        _connection.StateChanged -= OnStateChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
        StatusChanged = null;
        Reconnected = null;
    }
}

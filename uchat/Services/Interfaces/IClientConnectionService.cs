using Uchat.Shared.Protocol;

namespace uchat.Services;

public interface IClientConnectionService : IDisposable
{
    ConnectionState State { get; }

    event EventHandler<ConnectionState>? StateChanged;
    event EventHandler<Envelope>? PushReceived;

    Task ConnectAsync(CancellationToken ct = default);

    Task<Envelope> SendRequestAsync(string type, object? payload, CancellationToken ct = default);
}
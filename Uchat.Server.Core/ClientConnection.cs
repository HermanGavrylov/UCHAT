using System.Net.Sockets;
using Uchat.Shared.Protocol;
namespace Uchat.Server.Core;

public sealed class ClientConnection : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _cts;
    
    public long? AuthenticatedUserId { get; private set; }

    public void Authenticate(long userId)
    {
        AuthenticatedUserId = userId;
    }

    public ClientConnection(TcpClient client, CancellationToken serverToken)
    {
        _client = client;
        _stream = client.GetStream();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
    }

    public async Task SendAsync(Envelope env)
    {
        await _sendLock.WaitAsync(_cts.Token);
        try { await FrameIo.WriteAsync(_stream, env, _cts.Token); }
        finally { _sendLock.Release(); }
    }

    public async Task RunAsync(Func<ClientConnection, Envelope, Task> handle)
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var env = await FrameIo.ReadAsync(_stream, _cts.Token);
                if (env is null) break;
                await handle(this, env);
            }
        }
        catch (ProtocolException) { }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally { await DisposeAsync(); }
    }

    public ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _client.Dispose();
        _sendLock.Dispose();
        _cts.Dispose();
        return ValueTask.CompletedTask;
    }
}
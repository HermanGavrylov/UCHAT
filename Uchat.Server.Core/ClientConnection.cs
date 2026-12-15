
using System.Net.Sockets;
using Uchat.Shared.Protocol;

namespace Uchat.Server.Core;

public sealed class ClientConnection : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly Stream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _cts;

    private int _disposed;

    public long? AuthenticatedUserId { get; private set; }

    public ClientConnection(
        TcpClient client,
        Stream stream,
        CancellationToken serverToken)
    {
        _client = client;
        _stream = stream;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
    }

    public void Authenticate(long userId)
    {
        AuthenticatedUserId = userId;
    }

    public async Task SendAsync(Envelope env)
    {
        await _sendLock.WaitAsync(_cts.Token);

        try
        {
            await FrameIo.WriteAsync(_stream, env, _cts.Token);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async Task RunAsync(
        Func<ClientConnection, Envelope, Task> handle)
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var env = await FrameIo.ReadAsync(_stream, _cts.Token);

                if (env is null)
                    break;

                await handle(this, env);
            }
        }
        catch (ProtocolException) { }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            await DisposeAsync();
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return ValueTask.CompletedTask;

        _cts.Cancel();

        _stream.Dispose();
        _client.Dispose();
        _cts.Dispose();

        return ValueTask.CompletedTask;
    }
}

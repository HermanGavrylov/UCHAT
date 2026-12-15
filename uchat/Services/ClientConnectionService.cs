
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Uchat.Shared.Protocol;

namespace uchat.Services;

public sealed class ClientConnectionService : IClientConnectionService
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly ServerEndpoint _endpoint;

    private readonly ConcurrentDictionary<
        string,
        TaskCompletionSource<Envelope>
    > _pending = new();

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();

    private TcpClient? _tcp;
    private Stream? _stream;

    private long _nextId;
    private int _disposed;
    private int _state;

    public ClientConnectionService(ServerEndpoint endpoint)
    {
        _endpoint = endpoint;
    }

    public ConnectionState State =>
        (ConnectionState)Volatile.Read(ref _state);

    public event EventHandler<ConnectionState>? StateChanged;

    public event EventHandler<Envelope>? NotificationReceived;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        await _connectLock.WaitAsync(ct);

        try
        {
            if (State == ConnectionState.Connected)
                return;

            SetState(ConnectionState.Connecting);

            var tcp = new TcpClient();

            string certificatePath = Path.Combine(
                AppContext.BaseDirectory,
                "uchat-server.cer");

            X509Certificate2 pinnedCertificate;

            try
            {
                if (!File.Exists(certificatePath))
                {
                    throw new FileNotFoundException(
                        "Server certificate was not found.",
                        certificatePath);
                }

                pinnedCertificate = new X509Certificate2(certificatePath);
            }
            catch (Exception ex)
            {
                tcp.Dispose();
                SetState(ConnectionState.Disconnected);

                throw new ConnectionException(
                    "Cannot load uchat-server.cer. Copy the server certificate next to the client application.",
                    ex);
            }

            using (pinnedCertificate)
            {
                try
                {
                    using var cts =
                        CancellationTokenSource.CreateLinkedTokenSource(
                            ct,
                            _lifetime.Token);

                    cts.CancelAfter(ConnectTimeout);

                    await tcp.ConnectAsync(
                        _endpoint.Host,
                        _endpoint.Port,
                        cts.Token);

                    var sslStream = new SslStream(
                        tcp.GetStream(),
                        leaveInnerStreamOpen: false,
                        (_, certificate, _, _) =>
                            ValidatePinnedCertificate(
                                certificate,
                                pinnedCertificate));

                    await sslStream.AuthenticateAsClientAsync(
                        new SslClientAuthenticationOptions
                        {
                            TargetHost = _endpoint.Host,
                            EnabledSslProtocols =
                                SslProtocols.Tls12 | SslProtocols.Tls13,
                            CertificateRevocationCheckMode =
                                X509RevocationMode.NoCheck
                        },
                        cts.Token);

                    _tcp = tcp;
                    _stream = sslStream;

                    SetState(ConnectionState.Connected);

                    _ = ReadLoopAsync(sslStream, _lifetime.Token);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    tcp.Dispose();
                    SetState(ConnectionState.Disconnected);
                    throw;
                }
                catch (Exception ex) when (
                    ex is SocketException or
                    OperationCanceledException or
                    IOException or
                    AuthenticationException or
                    CryptographicException or
                    ObjectDisposedException)
                {
                    tcp.Dispose();
                    SetState(ConnectionState.Disconnected);

                    throw new ConnectionException(
                        "Cannot establish a secure connection to the server.",
                        ex);
                }
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private static bool ValidatePinnedCertificate(
        System.Security.Cryptography.X509Certificates.X509Certificate? certificate,
        X509Certificate2 pinnedCertificate)
    {
        if (certificate is null)
            return false;

        byte[] remoteHash = SHA256.HashData(
            certificate.GetRawCertData());

        byte[] pinnedHash = SHA256.HashData(
            pinnedCertificate.RawData);

        return CryptographicOperations.FixedTimeEquals(
            remoteHash,
            pinnedHash);
    }

    public async Task<Envelope> SendRequestAsync(
        string type,
        object? payload,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        Stream stream = _stream
            ?? throw new ConnectionException("Not connected.");

        string requestId = Interlocked
            .Increment(ref _nextId)
            .ToString(CultureInfo.InvariantCulture);

        var tcs = new TaskCompletionSource<Envelope>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        _pending[requestId] = tcs;

        try
        {
            JsonElement? element = payload is null
                ? null
                : JsonSerializer.SerializeToElement(payload);

            var envelope = new Envelope(type, requestId, element);

            using var cts =
                CancellationTokenSource.CreateLinkedTokenSource(
                    ct,
                    _lifetime.Token);

            cts.CancelAfter(RequestTimeout);

            await _writeLock.WaitAsync(cts.Token);

            try
            {
                await FrameIo.WriteAsync(stream, envelope, cts.Token);
            }
            finally
            {
                _writeLock.Release();
            }

            return await tcs.Task.WaitAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Teardown(stream);

            throw new ConnectionException(
                "The server did not answer in time.");
        }
        catch (Exception ex) when (
            ex is IOException or
            SocketException or
            ObjectDisposedException or
            ProtocolException)
        {
            throw new ConnectionException("Connection lost.", ex);
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
        }
    }

    private async Task ReadLoopAsync(
        Stream stream,
        CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                Envelope? envelope = await FrameIo.ReadAsync(stream, ct);

                if (envelope is null)
                    break;

                if (!string.IsNullOrEmpty(envelope.RequestId) &&
                    _pending.TryRemove(envelope.RequestId, out var tcs))
                {
                    tcs.TrySetResult(envelope);
                }
                else
                {
                    NotificationReceived?.Invoke(this, envelope);
                }
            }
        }
        catch (Exception ex) when (
            ex is IOException or
            SocketException or
            ObjectDisposedException or
            OperationCanceledException or
            ProtocolException)
        {
        }
        finally
        {
            Teardown(stream);
        }
    }

    private void Teardown(Stream? owner)
    {
        if (owner is null ||
            !ReferenceEquals(
                Interlocked.CompareExchange(ref _stream, null, owner),
                owner))
        {
            return;
        }

        owner.Dispose();

        Interlocked.Exchange(ref _tcp, null)?.Dispose();

        foreach (string key in _pending.Keys)
        {
            if (_pending.TryRemove(key, out var tcs))
            {
                tcs.TrySetException(
                    new ConnectionException("Connection lost."));
            }
        }

        SetState(ConnectionState.Disconnected);
    }

    private void SetState(ConnectionState newState)
    {
        if (Interlocked.Exchange(ref _state, (int)newState) != (int)newState)
            StateChanged?.Invoke(this, newState);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        _lifetime.Cancel();

        Teardown(_stream);

        StateChanged = null;
        NotificationReceived = null;

        _connectLock.Dispose();
        _writeLock.Dispose();
        _lifetime.Dispose();
    }
}

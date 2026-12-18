using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Uchat.Shared.Protocol;
using uchat.Models;

namespace uchat.Services;

public sealed class TcpFileService : IFileService, IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const int DefaultChunkSize = 32 * 1024;

    private readonly IClientConnectionService _connection;

    private readonly ConcurrentDictionary<string, Channel<Envelope>>
        _downloads = new();

    public TcpFileService(IClientConnectionService connection)
    {
        _connection = connection;
        _connection.PushReceived += OnPushReceived;
    }

    public event EventHandler<JsonElement>? FileShared;

    public async Task<JsonElement> UploadAsync(
        long conversationId,
        string filePath,
        string contentType = "application/octet-stream",
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("File not found.", filePath);

        var fileInfo = new FileInfo(filePath);

        await using var file = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            DefaultChunkSize,
            useAsync: true);

        JsonElement begin = await RequestAsync(
            "begin_upload",
            new
            {
                conversationId,
                fileName = fileInfo.Name,
                size = fileInfo.Length,
                contentType
            },
            cancellationToken);

        string transferId = begin.GetProperty("transferId").GetString()
            ?? throw new InvalidOperationException(
                "Server did not return an upload transfer ID.");

        int chunkSize = begin.TryGetProperty("chunkSize", out var chunkSizeElement)
            ? chunkSizeElement.GetInt32()
            : DefaultChunkSize;

        if (chunkSize <= 0 || chunkSize > DefaultChunkSize)
            throw new InvalidOperationException("Server returned an invalid chunk size.");

        byte[] buffer = new byte[chunkSize];
        long offset = 0;

        while (true)
        {
            int bytesRead = await file.ReadAsync(
                buffer.AsMemory(0, buffer.Length),
                cancellationToken);

            if (bytesRead == 0)
                break;

            string data = Convert.ToBase64String(buffer, 0, bytesRead);

            await RequestAsync(
                "upload_chunk",
                new
                {
                    transferId,
                    offset,
                    data
                },
                cancellationToken);

            offset += bytesRead;
        }

        return await RequestAsync(
            "complete_upload",
            new { transferId },
            cancellationToken);
    }

    public async Task<FileDetails> GetInfoAsync(
        long fileId,
        CancellationToken cancellationToken = default)
    {
        JsonElement info = await RequestAsync(
            "file_info",
            new { fileId },
            cancellationToken);

        return new FileDetails(
            info.GetProperty("id").GetInt64(),
            info.GetProperty("fileName").GetString() ?? "file",
            info.GetProperty("contentType").GetString() ?? "application/octet-stream",
            info.GetProperty("size").GetInt64());
    }

    public async Task DownloadAsync(
        long fileId,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        JsonElement response = await RequestAsync(
            "download_file",
            new { fileId },
            cancellationToken);

        string transferId = response.GetProperty("transferId").GetString()
            ?? throw new InvalidOperationException(
                "Server did not return a download transfer ID.");

        long expectedSize = response.GetProperty("size").GetInt64();
        string? expectedSha256 = response.TryGetProperty("sha256", out var hash)
            ? hash.GetString()
            : null;

        Channel<Envelope> channel = _downloads.GetOrAdd(
            transferId,
            _ => Channel.CreateUnbounded<Envelope>());

        string? directory = Path.GetDirectoryName(
            Path.GetFullPath(destinationPath));

        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporaryPath = destinationPath + ".part";
        long receivedBytes = 0;

        try
        {
            await using (var output = new FileStream(
                temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                DefaultChunkSize,
                useAsync: true))
            {
                while (true)
                {
                    Envelope message = await channel.Reader.ReadAsync(
                        cancellationToken);

                    if (message.Payload is not { } payload)
                        continue;

                    if (message.Type == "download_chunk")
                    {
                        long offset = payload.GetProperty("offset").GetInt64();

                        if (offset != receivedBytes)
                        {
                            throw new InvalidDataException(
                                $"Unexpected download offset. Expected {receivedBytes}, received {offset}.");
                        }

                        string base64 = payload.GetProperty("data").GetString()
                            ?? throw new InvalidDataException("Empty download chunk.");

                        byte[] chunk = Convert.FromBase64String(base64);

                        await output.WriteAsync(
                            chunk.AsMemory(),
                            cancellationToken);

                        receivedBytes += chunk.Length;

                        if (receivedBytes > expectedSize)
                        {
                            throw new InvalidDataException(
                                "Downloaded data exceeds the expected file size.");
                        }
                    }
                    else if (message.Type == "download_complete")
                    {
                        break;
                    }
                }

                await output.FlushAsync(cancellationToken);
            }

            if (receivedBytes != expectedSize)
            {
                throw new InvalidDataException(
                    $"Download size mismatch. Expected {expectedSize} bytes, received {receivedBytes}.");
            }

            if (!string.IsNullOrWhiteSpace(expectedSha256))
            {
                await using var input = File.OpenRead(temporaryPath);
                byte[] actualHash = await SHA256.HashDataAsync(
                    input,
                    cancellationToken);

                string actualSha256 = Convert.ToHexString(actualHash);

                if (!string.Equals(
                    actualSha256,
                    expectedSha256,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "Downloaded file SHA-256 checksum does not match.");
                }
            }

            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        catch
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);

            throw;
        }
        finally
        {
            _downloads.TryRemove(transferId, out _);
        }
    }

    private async Task<JsonElement> RequestAsync(
        string type,
        object? payload,
        CancellationToken cancellationToken)
    {
        Envelope response = await _connection.SendRequestAsync(
            type,
            payload,
            cancellationToken);

        if (response.Type != "ok" || response.Payload is not { } body)
        {
            throw new InvalidOperationException(
                $"{type} failed: {response.Payload}");
        }

        return body;
    }

    private void OnPushReceived(object? sender, Envelope push)
    {
        if (push.Type is "download_chunk" or "download_complete")
        {
            if (push.Payload is not { } payload ||
                !payload.TryGetProperty("transferId", out var transferIdElement))
            {
                return;
            }

            string? transferId = transferIdElement.GetString();

            if (string.IsNullOrWhiteSpace(transferId))
                return;

            Channel<Envelope> channel = _downloads.GetOrAdd(
                transferId,
                _ => Channel.CreateUnbounded<Envelope>());

            channel.Writer.TryWrite(push);
            return;
        }

        if (push.Type == "file_shared" && push.Payload is { } filePayload)
        {
            FileShared?.Invoke(this, filePayload);
        }
    }

    public void Dispose()
    {
        _connection.PushReceived -= OnPushReceived;

        foreach (var channel in _downloads.Values)
            channel.Writer.TryComplete();

        _downloads.Clear();
        FileShared = null;
    }
}
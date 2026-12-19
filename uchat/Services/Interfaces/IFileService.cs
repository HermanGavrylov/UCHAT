using System.Text.Json;
using uchat.Models;

namespace uchat.Services;

public interface IFileService
{
    event EventHandler<JsonElement>? FileShared;

    Task<JsonElement> UploadAsync(
        long conversationId,
        string filePath,
        string contentType = "application/octet-stream",
        CancellationToken cancellationToken = default);

    Task<FileDetails> GetInfoAsync(
        long fileId,
        CancellationToken cancellationToken = default);

    Task DownloadAsync(
        long fileId,
        string destinationPath,
        CancellationToken cancellationToken = default);
}
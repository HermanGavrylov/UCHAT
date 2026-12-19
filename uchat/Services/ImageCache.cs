using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;

namespace uchat.Services;

public sealed class ImageCache : IDisposable
{
    private const int DisplayWidth = 600;
    private const int FullWidth = 2000;

    private readonly IFileService _fileService;
    private readonly string _folder;
    private readonly ConcurrentDictionary<long, Lazy<Task<string>>> _downloads = new();

    public ImageCache(IFileService fileService)
    {
        _fileService = fileService;
        _folder = Path.Combine(
            Path.GetTempPath(),
            "uchat-images",
            Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
    }

    public Task<Bitmap> LoadAsync(long fileId) => LoadAsync(fileId, DisplayWidth);

    public Task<Bitmap> LoadFullAsync(long fileId) => LoadAsync(fileId, FullWidth);

    private async Task<Bitmap> LoadAsync(long fileId, int maxWidth)
    {
        Lazy<Task<string>> download = _downloads.GetOrAdd(
            fileId,
            id => new Lazy<Task<string>>(() => DownloadAsync(id)));

        string path;

        try
        {
            path = await download.Value;
        }
        catch
        {

            _downloads.TryRemove(fileId, out _);
            throw;
        }

        return await Task.Run(() =>
        {
            using FileStream stream = File.OpenRead(path);
            var bitmap = new Bitmap(stream);

            if (bitmap.PixelSize.Width <= maxWidth)
                return bitmap;

            int height = Math.Max(1, (int)((long)bitmap.PixelSize.Height * maxWidth / bitmap.PixelSize.Width));
            Bitmap scaled = bitmap.CreateScaledBitmap(new PixelSize(maxWidth, height));
            bitmap.Dispose();
            return scaled;
        });
    }

    private async Task<string> DownloadAsync(long fileId)
    {
        Directory.CreateDirectory(_folder);

        string path = Path.Combine(_folder, fileId.ToString(CultureInfo.InvariantCulture));

        if (!File.Exists(path))
            await _fileService.DownloadAsync(fileId, path);

        return path;
    }

    public void Dispose()
    {
        _downloads.Clear();

        try
        {
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);
        }
    }
}
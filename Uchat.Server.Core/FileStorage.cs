
namespace Uchat.Server.Core;

public sealed class FileStorage
{
    public string RootPath { get; }
    public string TempPath { get; }

    public FileStorage(string rootPath = "uploads")
    {
        RootPath = Path.GetFullPath(rootPath);
        TempPath = Path.Combine(RootPath, "temp");

        Directory.CreateDirectory(RootPath);
        Directory.CreateDirectory(TempPath);

        foreach (var file in Directory.GetFiles(TempPath))
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    public string CreateTemporaryPath()
    {
        return Path.Combine(
            TempPath,
            $"{Guid.NewGuid():N}.part");
    }

    public string CreatePermanentPath(string storageName)
    {
        return Path.Combine(RootPath, storageName);
    }

    public string CreateStorageName()
    {
        return Guid.NewGuid().ToString("N");
    }
}

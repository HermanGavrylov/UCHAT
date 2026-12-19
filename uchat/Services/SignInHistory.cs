using System.Diagnostics;

namespace uchat.Services;

public static class SignInHistory
{
    private static readonly string MarkerPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "uchat",
        "signed-in-before");

    public static bool HasSignedInBefore => File.Exists(MarkerPath);

    public static void Remember()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
            File.WriteAllText(MarkerPath, string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);
        }
    }
}
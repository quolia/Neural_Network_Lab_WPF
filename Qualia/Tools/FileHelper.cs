using System.IO;

namespace Qualia.Tools;

/// <summary>
/// All the paths are relative to the Working folder: it is the current directory of the program, see App.SetWorkingDirectory.
/// </summary>
public static class FileHelper
{
    public static string MainConfigName = "config.txt";
    public static string NotesName = "notes.txt";

    public static string ConfigPath = MainConfigName;
    public static string NotesPath = NotesName;

    public static readonly string NetworksPath = "Networks";
    public static readonly string DatasetsPath = "Datasets";
    public static readonly string MnistPath = Path.Combine(DatasetsPath, "MNIST");

    /// <summary>
    /// Returns the path relative to the Working folder. A path on another drive cannot be relative, it stays absolute.
    /// </summary>
    public static string GetRelativePath(string path)
    {
        return Path.GetRelativePath(Directory.GetCurrentDirectory(), path);
    }

    public static void InitWorkingDirectories()
    {
        // Existing directories are left as they are, the missing parent directories are created too.
        Directory.CreateDirectory(NetworksPath);
        Directory.CreateDirectory(MnistPath);
    }
}
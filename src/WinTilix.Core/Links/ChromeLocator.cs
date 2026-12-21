using Microsoft.Win32;

namespace WinTilix.Links;

/// <summary>
/// Finds Google Chrome: the "App Paths\chrome.exe" registration (machine, then user), then the usual
/// install folders. The registry and file lookups are injectable so the order can be tested.
/// </summary>
public sealed class ChromeLocator
{
    private const string AppPathKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
    private const string InstallSuffix = @"Google\Chrome\Application\chrome.exe";

    private readonly Func<RegistryHive, string?> _readAppPath;
    private readonly Func<string, bool> _fileExists;
    private readonly IReadOnlyList<string> _installFolders;

    public ChromeLocator(
        Func<RegistryHive, string?> readAppPath, Func<string, bool> fileExists, IReadOnlyList<string> installFolders)
    {
        _readAppPath = readAppPath;
        _fileExists = fileExists;
        _installFolders = installFolders;
    }

    public static ChromeLocator ForThisMachine() => new(
        ReadAppPath,
        File.Exists,
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ]);

    public string? Find()
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            var registered = Unquote(_readAppPath(hive));
            if (registered is not null && _fileExists(registered))
            {
                return registered;
            }
        }

        foreach (var folder in _installFolders)
        {
            if (string.IsNullOrEmpty(folder))
            {
                continue;
            }

            var candidate = Path.Combine(folder, InstallSuffix);
            if (_fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? Unquote(string? path)
    {
        var trimmed = path?.Trim().Trim('"').Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string? ReadAppPath(RegistryHive hive)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = root.OpenSubKey(AppPathKey);
            return key?.GetValue(null) as string;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

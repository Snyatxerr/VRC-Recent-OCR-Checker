using System.Text.Json;

namespace VrcRecentOcrChecker;

internal sealed class ToolAppContext
{
    public required string ToolRoot { get; init; }
    public required string SettingsPath { get; init; }
    public required string TempDirectory { get; init; }
    public required string VrChatLogDirectory { get; init; }
    public required ToolSettingsStore SettingsStore { get; init; }
    public required DebugLog DebugLog { get; init; }
}

internal static class AppContextFactory
{
    public static ToolAppContext Create(string[] args)
    {
        var toolRoot = ResolveToolRoot();
        var tempDirectory = Path.Combine(toolRoot, ".tmp");
        Directory.CreateDirectory(tempDirectory);

        var logDirectory = CommandLine.GetOption(args, "--vrchat-log-directory")
            ?? CommandLine.GetOption(args, "-VrChatLogDirectory")
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData",
                "LocalLow",
                "VRChat",
                "VRChat");

        var settingsPath = Path.Combine(toolRoot, "settings.json");
        var debugLog = new DebugLog(tempDirectory);
        var settingsStore = new ToolSettingsStore(settingsPath);

        return new ToolAppContext
        {
            ToolRoot = toolRoot,
            SettingsPath = settingsPath,
            TempDirectory = tempDirectory,
            VrChatLogDirectory = logDirectory,
            SettingsStore = settingsStore,
            DebugLog = debugLog
        };
    }

    private static string ResolveToolRoot()
    {
        var baseDirectory = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (File.Exists(Path.Combine(baseDirectory, "VrcRecentOcrChecker.exe")) ||
            File.Exists(Path.Combine(baseDirectory, "VrcRecentOcrChecker.dll")))
        {
            return baseDirectory;
        }

        var candidates = new List<string>();
        candidates.Add(baseDirectory);
        if (!string.IsNullOrWhiteSpace(Environment.CurrentDirectory))
        {
            candidates.Add(Environment.CurrentDirectory);
        }

        foreach (var start in candidates)
        {
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "settings.json")) ||
                    File.Exists(Path.Combine(dir.FullName, "VrcRecentOcrChecker.csproj")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return baseDirectory;
    }
}

internal static class CommandLine
{
    public static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i + 1 < args.Length ? args[i + 1] : null;
            }

            var prefix = name + "=";
            if (args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return args[i][prefix.Length..];
            }
        }
        return null;
    }
}

internal static class JsonOptions
{
    public static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = null,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}

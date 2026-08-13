using System.Text;
using System.Text.RegularExpressions;

namespace VrcRecentOcrChecker;

internal sealed class VrChatLogReader
{
    private readonly ToolAppContext _app;
    private string _lastCacheKey = string.Empty;
    private LogInfo? _lastInfo;
    private string _lastCachedStatus = string.Empty;

    public string LastLogStatus { get; private set; } = "ログはまだ読み込んでいません。";

    public VrChatLogReader(ToolAppContext app)
    {
        _app = app;
    }

    public LogInfo Parse(bool force = false, bool allLogFiles = false)
    {
        var started = DateTime.UtcNow;
        var settings = _app.SettingsStore.Load();
        var allFiles = GetLatestLogFiles();
        var files = allLogFiles ? allFiles : allFiles.TakeLast(1).ToList();

        var fileCacheKey = string.Join("||", files.Select(f => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"));
        var settingsCacheKey = string.Join("||", settings.IgnoredUserIds.Concat(settings.IgnoredDisplayNames));
        var cacheKey = $"{fileCacheKey}##{settingsCacheKey}";

        if (!force && _lastInfo != null && string.Equals(_lastCacheKey, cacheKey, StringComparison.Ordinal))
        {
            LastLogStatus = $"{(string.IsNullOrWhiteSpace(_lastCachedStatus) ? "ログはキャッシュ済み" : _lastCachedStatus)}（キャッシュ）";
            return _lastInfo;
        }

        var current = new Dictionary<string, KnownUser>(StringComparer.OrdinalIgnoreCase);
        var ignoredCurrent = new Dictionary<string, KnownUser>(StringComparer.OrdinalIgnoreCase);
        var ignoredDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var roomName = string.Empty;
        var location = string.Empty;
        var sourceFile = string.Empty;
        var lineCount = 0;
        var matchedLineCount = 0;

        var ignoredIds = settings.IgnoredUserIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var configuredIgnoredNames = settings.IgnoredDisplayNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var normalizedIgnoredNames = settings.IgnoredDisplayNames
            .Select(NameMatching.NormalizeName)
            .Where(v => v.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var file in files)
        {
            sourceFile = file.FullName;
            foreach (var line in ReadLinesShared(file.FullName))
            {
                lineCount++;
                if (!line.Contains("[Behaviour]", StringComparison.Ordinal))
                {
                    continue;
                }

                var room = Regex.Match(line, @"\[Behaviour\] Entering Room: (.+)$");
                if (room.Success)
                {
                    matchedLineCount++;
                    roomName = room.Groups[1].Value.Trim();
                    current.Clear();
                    ignoredCurrent.Clear();
                    ignoredDisplayNames.Clear();
                    continue;
                }

                var joinLocation = Regex.Match(line, @"\[Behaviour\] Joining (wrld_[A-Za-z0-9_\-:~()]+)");
                if (joinLocation.Success)
                {
                    matchedLineCount++;
                    location = joinLocation.Groups[1].Value;
                    continue;
                }

                var joined = Regex.Match(line, @"\[Behaviour\] OnPlayerJoined (.+) \((usr_[0-9a-fA-F\-]{36})\)");
                if (joined.Success)
                {
                    matchedLineCount++;
                    var displayName = joined.Groups[1].Value.Trim();
                    var userId = joined.Groups[2].Value;
                    if (IsIgnored(userId, displayName, ignoredIds, normalizedIgnoredNames))
                    {
                        ignoredDisplayNames[userId] = displayName;
                        ignoredCurrent[userId] = new KnownUser(displayName, userId, SettingsRegistered: true);
                        current.Remove(userId);
                        continue;
                    }

                    ignoredCurrent.Remove(userId);
                    current[userId] = new KnownUser(displayName, userId);
                    continue;
                }

                var left = Regex.Match(line, @"\[Behaviour\] OnPlayerLeft (.+) \((usr_[0-9a-fA-F\-]{36})\)");
                if (left.Success)
                {
                    matchedLineCount++;
                    var displayName = left.Groups[1].Value.Trim();
                    var userId = left.Groups[2].Value;
                    if (IsIgnored(userId, displayName, ignoredIds, normalizedIgnoredNames))
                    {
                        ignoredDisplayNames.Remove(userId);
                        ignoredCurrent.Remove(userId);
                        continue;
                    }
                    current.Remove(userId);
                }
            }
        }

        var ignoredUsers = ignoredCurrent.Values.OrderBy(v => v.DisplayName, StringComparer.CurrentCulture).ToList();
        var users = current.Values.OrderBy(v => v.DisplayName, StringComparer.CurrentCulture).ToList();
        var info = new LogInfo(roomName, location, sourceFile, users, ignoredUsers);
        _lastInfo = info;
        _lastCacheKey = cacheKey;

        var elapsedMs = (int)(DateTime.UtcNow - started).TotalMilliseconds;
        LastLogStatus = $"ログ読み込み完了: {users.Count}人, {files.Count}/{allFiles.Count}ファイル, {lineCount}行, {elapsedMs}ms";
        _lastCachedStatus = LastLogStatus;
        _app.DebugLog.Write($"Parse log done. Force={force}, AllLogFiles={allLogFiles}, Files={files.Count}/{allFiles.Count}, Lines={lineCount}, MatchedLines={matchedLineCount}, Users={users.Count}, Source='{sourceFile}'");
        return info;
    }

    private List<FileInfo> GetLatestLogFiles()
    {
        try
        {
            if (!Directory.Exists(_app.VrChatLogDirectory))
            {
                LastLogStatus = $"ログフォルダが見つかりません: {_app.VrChatLogDirectory}";
                return [];
            }

            var files = new DirectoryInfo(_app.VrChatLogDirectory)
                .GetFiles("output_log_*.txt")
                .OrderBy(f => f.CreationTimeUtc)
                .ThenBy(f => f.LastWriteTimeUtc)
                .ToList();
            LastLogStatus = $"ログファイル数: {files.Count}";
            return files;
        }
        catch (Exception ex)
        {
            LastLogStatus = $"ログ読み込みエラー: {ex.Message}";
            return [];
        }
    }

    private IEnumerable<string> ReadLinesShared(string path)
    {
        FileStream? stream = null;
        StreamReader? reader = null;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            reader = new StreamReader(stream, Encoding.UTF8, true);
            while (!reader.EndOfStream)
            {
                yield return reader.ReadLine() ?? string.Empty;
            }
        }
        finally
        {
            reader?.Dispose();
            if (reader == null)
            {
                stream?.Dispose();
            }
        }
    }

    private static bool IsIgnored(string userId, string displayName, HashSet<string> ignoredIds, HashSet<string> normalizedIgnoredNames)
    {
        if (ignoredIds.Contains(userId))
        {
            return true;
        }

        var normalized = NameMatching.NormalizeName(displayName);
        return normalized.Length > 0 && normalizedIgnoredNames.Contains(normalized);
    }
}

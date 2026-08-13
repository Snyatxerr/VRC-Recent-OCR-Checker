namespace VrcRecentOcrChecker;

internal sealed class LooseMatchSet
{
    public Dictionary<string, string> LineKeys { get; } = new(StringComparer.Ordinal);
    public HashSet<string> UserIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, OcrMatch> Details { get; } = new(StringComparer.Ordinal);
}

internal sealed partial class RecentOcrState
{
    private const int MinimumAcceptedOcrNameLength = 4;

    public List<string> RecentLines { get; } = [];
    public Dictionary<string, int> RecentLineDisplayNumbers { get; private set; } = new(StringComparer.Ordinal);
    public Dictionary<string, OcrMatch> RecentLineMatches { get; private set; } = new(StringComparer.Ordinal);
    public HashSet<string> RecentResolvedUserIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<OcrDiscardedLine> DiscardedLines { get; } = [];
    public List<ScoreMatrixEntry> ScoreMatrix { get; private set; } = [];
    public bool EnableLoosePostOcrMatching { get; set; }
    public bool HideMatchedPairs { get; set; }
    public int ReadTargetEntries { get; set; }
    public string LastCandidateStatus { get; set; } = "確認候補はまだ計算されていません。";
    public string LastOcrStatus { get; set; } = "OCRはまだ実行していません。";
    public string LastOcrImageSource { get; set; } = "なし";
    public string LastRawOcrText { get; set; } = string.Empty;

    public void Clear()
    {
        RecentLines.Clear();
        RecentLineDisplayNumbers = new Dictionary<string, int>(StringComparer.Ordinal);
        RecentLineMatches = new Dictionary<string, OcrMatch>(StringComparer.Ordinal);
        RecentResolvedUserIds.Clear();
        DiscardedLines.Clear();
        ScoreMatrix = [];
        LastRawOcrText = string.Empty;
        LastOcrImageSource = "なし";
        LastCandidateStatus = "確認候補はまだ計算されていません。";
        ReadTargetEntries = 0;
        HideMatchedPairs = false;
    }

    public bool AddRecentLine(string line, int displayIndex = 0)
    {
        if (displayIndex <= 0)
        {
            displayIndex = GetNextDisplayNumber();
        }

        var cleanLine = CleanOcrLine(line);
        var cleanNorm = NameMatching.NormalizeName(cleanLine);
        if (cleanNorm.Length < MinimumAcceptedOcrNameLength)
        {
            return false;
        }
        if (IsIgnoredOcrLine(cleanLine))
        {
            return false;
        }
        if (RecentLines.Any(existing => NameMatching.NormalizeName(existing) == cleanNorm))
        {
            return false;
        }

        RecentLines.Add(cleanLine);
        SetDisplayNumber(cleanLine, displayIndex);
        return true;
    }

    public void AddDiscarded(OcrDiscardedLine line)
    {
        DiscardedLines.Add(line);
    }

    public void SetDisplayNumber(string line, int displayIndex)
    {
        if (string.IsNullOrWhiteSpace(line) || displayIndex <= 0)
        {
            return;
        }

        var key = GetRecentLineKey(line);
        if (key.Length == 0)
        {
            return;
        }

        if (!RecentLineDisplayNumbers.TryGetValue(key, out var existing) || existing > displayIndex)
        {
            RecentLineDisplayNumbers[key] = displayIndex;
        }
    }

    public int GetDisplayNumber(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return int.MaxValue;
        }

        var key = GetRecentLineKey(line);
        return key.Length > 0 && RecentLineDisplayNumbers.TryGetValue(key, out var value) ? value : int.MaxValue;
    }

    public IReadOnlyList<string> SortRecentLines(IEnumerable<string> lines)
    {
        return lines
            .OrderBy(GetDisplayNumber)
            .ThenBy(v => v, StringComparer.Ordinal)
            .ToList();
    }

    public OcrMatch? GetLineMatch(string line)
    {
        var key = GetRecentLineKey(line);
        return key.Length > 0 && RecentLineMatches.TryGetValue(key, out var match) ? match : null;
    }

    public IReadOnlyList<string> GetDiffCandidates(IReadOnlyList<KnownUser> currentUsers)
    {
        var candidates = new List<string>();
        var looseMatches = GetOptionalLoosePostOcrMatches(currentUsers);

        foreach (var line in RecentLines)
        {
            if (GetLineMatch(line) != null)
            {
                continue;
            }

            var lineKey = NameMatching.NormalizeName(line);
            if (looseMatches.LineKeys.ContainsKey(lineKey))
            {
                continue;
            }

            if (!candidates.Contains(line))
            {
                candidates.Add(line);
            }
        }
        return candidates;
    }

    public void ResolveMatches(IReadOnlyList<KnownUser> currentUsers, DebugLog? debugLog = null, string reason = "manual")
    {
        RecentLineMatches = new Dictionary<string, OcrMatch>(StringComparer.Ordinal);
        RecentResolvedUserIds.Clear();
        ScoreMatrix = [];

        var lines = SortRecentLines(RecentLines).ToList();
        var users = currentUsers.ToList();
        if (lines.Count == 0 || users.Count == 0)
        {
            debugLog?.Write($"Resolve matches skipped. Reason={reason}, Lines={lines.Count}, Users={users.Count}");
            return;
        }

        var rawScores = new MatchScore[lines.Count][];
        for (var i = 0; i < lines.Count; i++)
        {
            rawScores[i] = users.Select(user => NameMatching.GetNameMatchScore(lines[i], user.DisplayName)).ToArray();
        }

        var weights = new double[lines.Count][];
        for (var i = 0; i < lines.Count; i++)
        {
            weights[i] = new double[users.Count];
            var ordered = rawScores[i].OrderByDescending(s => s.Score).ToList();
            var bestScoreValue = ordered.Count > 0 ? ordered[0].Score : 0.0;
            var secondScoreValue = ordered.Count > 1 ? ordered[1].Score : 0.0;

            for (var j = 0; j < users.Count; j++)
            {
                var score = rawScores[i][j];
                var eligible = score.IsMatch;
                var eligibilityReason = score.Reason;
                if (eligible && score.Score < 0.88 && score.Score - secondScoreValue < 0.08)
                {
                    eligible = false;
                    eligibilityReason = "ambiguous_below_margin";
                }

                weights[i][j] = eligible ? score.Score : 0.0;
                ScoreMatrix.Add(new ScoreMatrixEntry(
                    i,
                    GetDisplayNumber(lines[i]),
                    lines[i],
                    j,
                    users[j].DisplayName,
                    users[j].UserId,
                    score.IsMatch,
                    eligible,
                    score.Score,
                    score.Reason,
                    eligibilityReason,
                    bestScoreValue,
                    secondScoreValue,
                    NameMatching.NormalizeName(lines[i]),
                    NameMatching.NormalizeName(users[j].DisplayName),
                    NameMatching.NormalizeNameLoose(lines[i]),
                    NameMatching.NormalizeNameLoose(users[j].DisplayName)));
            }
        }

        foreach (var assignment in BipartiteMatcher.GetMaxWeightAssignments(weights))
        {
            var line = lines[assignment.Row];
            var user = users[assignment.Column];
            var score = rawScores[assignment.Row][assignment.Column];
            if (!score.IsMatch || string.IsNullOrWhiteSpace(user.UserId))
            {
                continue;
            }

            var key = GetRecentLineKey(line);
            var second = ScoreMatrix
                .Where(e => e.OcrText == line)
                .OrderByDescending(e => e.Score)
                .Skip(1)
                .Select(e => e.Score)
                .FirstOrDefault();

            RecentLineMatches[key] = new OcrMatch(line, key, GetDisplayNumber(line), user.DisplayName, user.UserId, score.Score, score.Reason, "base", second);
            RecentResolvedUserIds.Add(user.UserId);
        }

        debugLog?.Write($"Resolve matches done. Reason={reason}, Lines={lines.Count}, Users={users.Count}, Matrix={ScoreMatrix.Count}, Matches={RecentResolvedUserIds.Count}");
    }

    public LooseMatchSet GetOptionalLoosePostOcrMatches(IReadOnlyList<KnownUser> currentUsers)
    {
        var set = new LooseMatchSet();
        if (!EnableLoosePostOcrMatching)
        {
            return set;
        }

        foreach (var userId in RecentResolvedUserIds)
        {
            if (!string.IsNullOrWhiteSpace(userId))
            {
                set.UserIds.Add(userId);
            }
        }

        foreach (var line in RecentLines)
        {
            var lineKey = NameMatching.NormalizeName(line);
            if (lineKey.Length == 0 || set.LineKeys.ContainsKey(lineKey) || GetLineMatch(line) != null)
            {
                continue;
            }

            var looseMatch = NameMatching.GetBestStatusSafeLooseUserMatch(line, currentUsers, set.UserIds);
            if (looseMatch.IsMatch && looseMatch.User != null)
            {
                var matchedUser = looseMatch.User;
                set.UserIds.Add(matchedUser.UserId);
                set.LineKeys[lineKey] = matchedUser.DisplayName;
                set.Details[lineKey] = new OcrMatch(
                    line,
                    lineKey,
                    GetDisplayNumber(line),
                    matchedUser.DisplayName,
                    matchedUser.UserId,
                    looseMatch.Score,
                    looseMatch.Reason,
                    "optional_loose",
                    looseMatch.SecondScore);
            }
        }

        return set;
    }

    public static string GetRecentLineKey(string line)
    {
        var key = NameMatching.NormalizeName(line);
        return key.Length < MinimumAcceptedOcrNameLength ? string.Empty : key;
    }

    public static string CleanOcrLine(string line)
    {
        var cleaned = RegexZeroWidth().Replace(line ?? string.Empty, string.Empty).Trim();
        return RegexMultiSpace().Replace(cleaned, " ");
    }

    public static bool IsIgnoredOcrLine(string line)
    {
        var norm = NameMatching.NormalizeName(line);
        return OcrIgnoredWords.Any(word => norm == NameMatching.NormalizeName(word));
    }

    public static readonly string[] OcrIgnoredWords =
    [
        "social", "recent", "recently", "friends", "groups", "search",
        "online", "offline", "instance", "in instance", "invite", "join",
        "オンライン", "オ ン ラ イ ン", "オフライン", "取り込み中", "取 り 込 み 中",
        "退席中", "応答不可", "きいてみてね", "き い て み て ね", "だれでもおいで",
        "だ れ で も お い で"
    ];

    private int GetNextDisplayNumber()
    {
        return RecentLineDisplayNumbers.Count == 0
            ? 1
            : RecentLineDisplayNumbers.Values.Where(v => v < int.MaxValue).DefaultIfEmpty(0).Max() + 1;
    }

    [System.Text.RegularExpressions.GeneratedRegex("[\\u200B-\\u200D\\uFEFF]")]
    private static partial System.Text.RegularExpressions.Regex RegexZeroWidth();

    [System.Text.RegularExpressions.GeneratedRegex("\\s{2,}")]
    private static partial System.Text.RegularExpressions.Regex RegexMultiSpace();
}

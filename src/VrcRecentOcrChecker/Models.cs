using System.Drawing;

namespace VrcRecentOcrChecker;

internal sealed record KnownUser(string DisplayName, string UserId, bool SettingsRegistered = false);

internal sealed class ToolSettings
{
    public int SettingsVersion { get; set; } = 1;
    public Rectangle? RecentOcrRectangle { get; set; }
    public List<string> IgnoredUserIds { get; set; } = [];
    public List<string> IgnoredDisplayNames { get; set; } = [];
    public bool EnableLoosePostOcrMatching { get; set; }
}

internal sealed record LogInfo(
    string RoomName,
    string Location,
    string SourceFile,
    IReadOnlyList<KnownUser> Users,
    IReadOnlyList<KnownUser> IgnoredUsers);

internal sealed record OcrDiscardedLine(
    string Source,
    int Page,
    string Raw,
    string Cleaned,
    string Normalized,
    string Reason,
    int DisplayIndex = 0,
    int SlotIndex = -1);

internal sealed record ParsedOcrLine(string Text, int DisplayIndex, int SlotIndex = -1, int AbsoluteSlotIndex = -1);

internal sealed record OcrLineInfo(
    string Text,
    IReadOnlyList<string> Words,
    double Left,
    double Top,
    double Right,
    double Bottom,
    double Width,
    double Height,
    double CenterX,
    double CenterY);

internal sealed record DetailedOcrResult(
    string Text,
    string EngineLanguage,
    int ImageWidth,
    int ImageHeight,
    IReadOnlyList<OcrLineInfo> Lines);

internal sealed record MatchScore(bool IsMatch, double Score, string Reason);

internal sealed record BestUserMatch(bool IsMatch, KnownUser? User, double Score, string Reason, double SecondScore);

internal sealed record OcrMatch(
    string Line,
    string LineKey,
    int DisplayIndex,
    string DisplayName,
    string UserId,
    double Score,
    string Reason,
    string MatchType,
    double SecondScore);

internal sealed record ScoreMatrixEntry(
    int OcrIndex,
    int OcrDisplayIndex,
    string OcrText,
    int UserIndex,
    string UserDisplayName,
    string UserId,
    bool IsRawMatch,
    bool IsEligible,
    double Score,
    string Reason,
    string EligibilityReason,
    double RowBestScore,
    double RowSecondScore,
    string CandidateNormalized,
    string KnownNormalized,
    string CandidateLooseNormalized,
    string KnownLooseNormalized);

internal sealed record Assignment(int Row, int Column, double Weight);

internal sealed record OcrAreaCheckResult(
    int AcceptedLineCount,
    int DiscardedLineCount,
    IReadOnlyList<string> SampleLines,
    string OcrSource,
    int RawCharCount,
    int StructuredLineCount,
    int ImageWidth,
    int ImageHeight);

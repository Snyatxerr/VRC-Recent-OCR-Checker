using System.Drawing;
using System.Text.Json;

namespace VrcRecentOcrChecker;

internal sealed class MainForm : Form
{
    private const int RecentGridColumns = 4;
    private const int RecentGridRows = 9;
    private const int ExtraRecentReadEntries = 3;

    private readonly ToolAppContext _app;
    private readonly VrChatLogReader _logReader;
    private readonly RecentOcrState _state = new();
    private readonly OcrPipeline _ocr;
    private LogInfo _logInfo = new("", "", "", [], []);
    private Rectangle? _lastCaptureRect;
    private bool _suppressSettingEvents;

    private readonly Label _status = new();
    private readonly Button _reloadButton = new();
    private readonly Button _ocrButton = new();
    private readonly Button _clearButton = new();
    private readonly Button _reselectButton = new();
    private readonly CheckBox _reuseArea = new();
    private readonly CheckBox _looseMatch = new();
    private readonly CheckBox _hideMatched = new();
    private readonly ListView _currentBox = new();
    private readonly ListView _ocrBox = new();
    private readonly ListView _candidateBox = new();

    private readonly Color _colorMuted = Color.FromArgb(93, 101, 115);
    private readonly Color _colorText = Color.FromArgb(31, 35, 42);
    private readonly Color _colorMatched = Color.FromArgb(24, 116, 86);
    private readonly Color _colorLoose = Color.FromArgb(37, 99, 163);
    private readonly Color _colorCandidate = Color.FromArgb(171, 99, 0);
    private readonly Color _colorMissing = Color.FromArgb(170, 50, 68);
    private readonly Color _colorExtra = Color.FromArgb(125, 72, 190);

    public MainForm(ToolAppContext app, string previewPath = "")
    {
        _app = app;
        _logReader = new VrChatLogReader(app);
        _ocr = new OcrPipeline(app, _state);

        Text = "VRC 最近会ったユーザー OCR Checker";
        Width = 1280;
        Height = 820;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Meiryo UI", 9);
        BackColor = Color.FromArgb(246, 247, 249);

        LoadSettings();
        InitializeUi();
        WireEvents();

        if (!string.IsNullOrWhiteSpace(previewPath))
        {
            LoadPreviewData();
        }
        UpdateView("shown", refreshCandidates: true, refreshLog: string.IsNullOrWhiteSpace(previewPath), resolveMatches: true);
    }

    public void RenderPreview(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? _app.TempDirectory);
        using var bitmap = new Bitmap(Width, Height);
        DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
        bitmap.Save(path);

        var metadata = new
        {
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
            Screenshot = Path.GetFileName(path),
            Status = _status.Text,
            HideMatchedPairs = _state.HideMatchedPairs,
            LoosePostOcrMatching = _state.EnableLoosePostOcrMatching,
            OcrImageSource = _state.LastOcrImageSource,
            LogUserCount = GetAllUsersForDisplay().Count,
            ReadTargetEntries = _state.ReadTargetEntries,
            OcrLineCount = _state.RecentLines.Count,
            MatchedUserCount = GetResolvedCurrentUserDisplayCount(),
            DiscardedLineCount = _state.DiscardedLines.Count,
            LogRows = GetListViewRows(_currentBox),
            OcrRows = GetListViewRows(_ocrBox),
            CandidateAndDebugRows = GetListViewRows(_candidateBox),
            ReuseSavedOcrArea = _reuseArea.Checked
        };
        File.WriteAllText(path + ".json", JsonSerializer.Serialize(metadata, JsonOptions.Indented));
    }

    private void InitializeUi()
    {
        _status.SetBounds(12, 10, 1238, 48);
        _status.AutoSize = false;
        _status.Text = "起動中...";
        _status.BackColor = Color.White;
        _status.ForeColor = Color.FromArgb(35, 39, 47);
        _status.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_status);

        _reloadButton.Text = "ログを再読み込み";
        _reloadButton.SetBounds(12, 58, 118, 32);
        _ocrButton.Text = "最近会ったユーザーをOCR";
        _ocrButton.SetBounds(138, 58, 170, 32);
        _clearButton.Text = "OCR結果をクリア";
        _clearButton.SetBounds(316, 58, 120, 32);
        _reuseArea.Text = "前回のOCR範囲を使う";
        _reuseArea.SetBounds(452, 64, 195, 24);
        _reuseArea.Checked = _lastCaptureRect.HasValue &&
            _lastCaptureRect.Value.Width > 0 &&
            _lastCaptureRect.Value.Height > 0;
        _looseMatch.Text = "OCR後のゆるい照合";
        _looseMatch.SetBounds(650, 64, 210, 24);
        _looseMatch.Checked = _state.EnableLoosePostOcrMatching;
        _hideMatched.Text = "一致済みを隠す";
        _hideMatched.SetBounds(898, 64, 160, 24);
        _hideMatched.Checked = _state.HideMatchedPairs;
        _reselectButton.Text = "OCR範囲を選び直す";
        _reselectButton.SetBounds(1078, 58, 173, 32);
        Controls.AddRange([_reloadButton, _ocrButton, _clearButton, _reuseArea, _looseMatch, _hideMatched, _reselectButton]);

        AddLabel("ログ上の現在インスタンス内ユーザー", 12, 105, 380);
        AddLabel("OCRで読み取った最近会ったユーザー", 410, 105, 410);
        AddLabel("確認候補 / 採用しなかったOCR行", 846, 105, 405);

        ConfigureListView(_currentBox, 20, 130, 380, 610, [("", 26), ("ログユーザー", 150), ("OCR", 92), ("理由", 126)]);
        ConfigureListView(_ocrBox, 418, 130, 410, 610, [("#", 34), ("OCR", 152), ("ログユーザー", 138), ("理由", 118)]);
        ConfigureListView(_candidateBox, 846, 130, 405, 610, [("種別", 64), ("#", 36), ("テキスト", 150), ("理由", 145)]);
    }

    private void WireEvents()
    {
        _reloadButton.Click += (_, _) =>
        {
            _state.HideMatchedPairs = false;
            _hideMatched.Checked = false;
            UpdateView("reload-log", refreshCandidates: true, refreshLog: true, resolveMatches: true);
        };

        _clearButton.Click += (_, _) =>
        {
            _state.Clear();
            UpdateView("clear-ocr", refreshCandidates: true, refreshLog: false, resolveMatches: false);
        };

        _looseMatch.CheckedChanged += (_, _) =>
        {
            if (_suppressSettingEvents)
            {
                return;
            }
            _state.EnableLoosePostOcrMatching = _looseMatch.Checked;
            var settings = _app.SettingsStore.Load();
            settings.EnableLoosePostOcrMatching = _state.EnableLoosePostOcrMatching;
            _app.SettingsStore.Save(settings);
            UpdateView("loose-post-ocr-toggle", refreshCandidates: true, refreshLog: false, resolveMatches: false);
        };

        _hideMatched.CheckedChanged += (_, _) =>
        {
            _state.HideMatchedPairs = _hideMatched.Checked;
            UpdateView("hide-matched-toggle", refreshCandidates: true, refreshLog: false, resolveMatches: false);
        };

        _reselectButton.Click += (_, _) => ReselectOcrArea();
        _ocrButton.Click += (_, _) => StartRecentOcr();
    }

    private void ReselectOcrArea()
    {
        try
        {
            _reselectButton.Enabled = false;
            _app.DebugLog.StartSession();
            var rect = OcrAreaSelection.RequestConfirmedRectangle(this, _ocr, _app);
            if (rect != null)
            {
                _lastCaptureRect = rect.Value;
                _state.LastOcrStatus = $"OCR範囲を保存しました: X={rect.Value.X}, Y={rect.Value.Y}, W={rect.Value.Width}, H={rect.Value.Height}";
            }
            else
            {
                _state.LastOcrStatus = "OCR範囲の選択をキャンセルしました。保存済み範囲は変更していません。";
            }
            LoadSettings();
            UpdateView("reselect-ocr-area", refreshCandidates: true, refreshLog: false, resolveMatches: false);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "OCR範囲の確認結果", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _reselectButton.Enabled = true;
        }
    }

    private void StartRecentOcr()
    {
        try
        {
            _ocrButton.Enabled = false;
            _app.DebugLog.StartSession();
            _state.Clear();
            _state.HideMatchedPairs = false;
            _hideMatched.Checked = false;
            _state.LastOcrStatus = "OCR状態をリセットしました。キャプチャ待機中です。";
            SetRows(_ocrBox, GetOcrDisplayEntries());
            ClearCandidates("start-recent-ocr-reset");
            UpdateView("start-recent-ocr-reset", refreshCandidates: false, refreshLog: true, resolveMatches: false);

            var readTarget = GetRecentReadTargetEntries();
            _state.ReadTargetEntries = readTarget;
            var visibleSlots = RecentGridColumns * RecentGridRows;
            var maxPages = Math.Max(1, (int)Math.Ceiling(readTarget / (double)visibleSlots));
            var sessionSeenSlots = 0;

            for (var page = 1; page <= maxPages; page++)
            {
                var settings = _app.SettingsStore.Load();
                var hasReusableArea = _reuseArea.Checked && settings.RecentOcrRectangle is { } saved && saved.Width > 0 && saved.Height > 0;
                var needsSelection = page == 1 && !hasReusableArea;
                var message = hasReusableArea
                    ? $"保存済みのOCR範囲から最近会ったユーザー一覧をキャプチャします。\r\nページ {page} / {maxPages}\r\nVRChat側で正しい最近会ったユーザー一覧が表示されていることを確認して OK を押してください。"
                    : page == 1
                        ? $"最近会ったユーザー一覧の範囲を選択してください。\r\nVRChat側で Social > Recent（最近会ったユーザー）を開き、ユーザーカード一覧の左上から右下までをドラッグで囲んでください。\r\n名前だけではなく、4列×9行のカード全体が入るように選択してください。\r\nページ {page} / {maxPages}"
                        : $"VRChat側で最近会ったユーザー一覧を次のユーザーまでスクロールしてから OK を押してください。\r\n同じOCR範囲をキャプチャします。ページ {page} / {maxPages}";

                if (MessageBox.Show(this, message, "最近会ったユーザーOCR", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                {
                    break;
                }

                var rect = hasReusableArea ? settings.RecentOcrRectangle : _lastCaptureRect;
                if (needsSelection)
                {
                    rect = OcrAreaSelection.RequestConfirmedRectangle(this, _ocr, _app);
                    LoadSettings();
                    if (rect == null)
                    {
                        break;
                    }
                }
                if (rect == null)
                {
                    break;
                }
                _lastCaptureRect = rect.Value;

                CaptureAndReadPage(rect.Value, page, readTarget, sessionSeenSlots);
                UpdateView("view", refreshCandidates: true, refreshLog: false, resolveMatches: false);
                sessionSeenSlots += visibleSlots;

                if (page < maxPages)
                {
                    var next = MessageBox.Show(this, "最近会ったユーザー一覧の次ページもキャプチャしますか？\r\n終了する場合は「いいえ」を押してください。", "最近会ったユーザーOCR", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (next != DialogResult.Yes) break;
                }
            }
        }
        catch (Exception ex)
        {
            _app.DebugLog.Write($"OCR error: {ex}");
            MessageBox.Show(this, ex.Message, "OCRエラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _state.ResolveMatches(_logInfo.Users, _app.DebugLog, "ocr-finished");
            WriteDiagnosticSnapshot("ocr-finished");
            UpdateView("start-recent-ocr-finished", refreshCandidates: true, refreshLog: false, resolveMatches: false);
            _ocrButton.Enabled = true;
        }
    }

    private void CaptureAndReadPage(Rectangle rect, int page, int readTarget, int sessionSeenSlots)
    {
        var previousWindowState = WindowState;
        WindowState = FormWindowState.Minimized;
        Application.DoEvents();
        Thread.Sleep(300);

        string? imagePath = null;
        string? preprocessedImagePath = null;
        try
        {
            imagePath = _ocr.CaptureRectangle(rect);
            var ocrImagePath = imagePath;
            var source = "元キャプチャ";
            try
            {
                preprocessedImagePath = _ocr.ConvertToNameTextOcrImage(imagePath);
                ocrImagePath = preprocessedImagePath;
                source = "名前部分を前処理した画像";
            }
            catch (Exception ex)
            {
                source = "元キャプチャ（前処理失敗）";
                _state.LastOcrStatus = $"ページ {page}: 前処理に失敗したため、元キャプチャでOCRします。";
                _app.DebugLog.Write($"Page {page}: preprocessing failed: {ex.Message}");
            }

            _state.LastOcrImageSource = source;
            var result = _ocr.InvokeWindowsOcr(ocrImagePath);
            _state.LastRawOcrText = result.Text;

            var linesBefore = _state.RecentLines.Count;
            var structured = result.Lines;
            var parsed = _ocr.ConvertOcrStructuredLinesToLines(structured, result.ImageWidth, result.ImageHeight, readTarget, sessionSeenSlots, page).ToList();
            var adoptionRate = structured.Count > 0 ? parsed.Count / (double)structured.Count : 0.0;
            var lowAdoption = structured.Count >= 6 && adoptionRate < 0.15;
            if (result.Text.Length > 0 && (parsed.Count == 0 || lowAdoption))
            {
                var fallback = _ocr.ConvertOcrTextToLines(result.Text, page);
                parsed = parsed.Count == 0 ? fallback.ToList() : parsed.Concat(fallback).ToList();
            }

            var fallbackDisplayIndex = sessionSeenSlots;
            foreach (var parsedLine in parsed)
            {
                var displayIndex = parsedLine.DisplayIndex;
                if (displayIndex <= 0)
                {
                    fallbackDisplayIndex++;
                    displayIndex = fallbackDisplayIndex;
                }
                if (readTarget > 0 && displayIndex > readTarget)
                {
                    _state.AddDiscarded(new OcrDiscardedLine("parsed-line", page, parsedLine.Text, parsedLine.Text, NameMatching.NormalizeName(parsedLine.Text), "beyond_read_target", displayIndex));
                    break;
                }
                _state.AddRecentLine(parsedLine.Text, displayIndex);
            }
            _state.ResolveMatches(_logInfo.Users, _app.DebugLog, $"page{page}");
            var added = _state.RecentLines.Count - linesBefore;
            var diagnosticLeaf = Path.GetFileName(_app.DebugLog.DiagnosticPath) ?? "なし";
            _state.LastOcrStatus = $"直近OCRページ {page}: 元画像 {source}; 生文字数 {result.Text.Length}; 解析行 {parsed.Count}; 追加行 {added}; 診断 {diagnosticLeaf}";
        }
        finally
        {
            TryDelete(imagePath);
            TryDelete(preprocessedImagePath);
            _ocr.CleanupTemporaryFiles();
            WindowState = previousWindowState;
            Application.DoEvents();
        }
    }

    private void UpdateView(string reason, bool refreshCandidates, bool refreshLog, bool resolveMatches)
    {
        try
        {
            if (refreshLog || string.IsNullOrWhiteSpace(_logInfo.SourceFile))
            {
                _logInfo = _logReader.Parse(force: refreshLog);
            }
            if (resolveMatches && _state.RecentLines.Count > 0)
            {
                _state.ResolveMatches(_logInfo.Users, _app.DebugLog, reason);
            }

            SetRows(_currentBox, GetLogDisplayEntries());
            SetRows(_ocrBox, GetOcrDisplayEntries());
            var candidates = refreshCandidates ? RefreshCandidates(reason) : ClearCandidates(reason);

            var displayLogUserCount = GetAllUsersForDisplay().Count;
            var resolvedLogUserCount = GetResolvedCurrentUserDisplayCount();
            var logStatus = string.Equals(_logInfo.SourceFile, "ui-preview", StringComparison.OrdinalIgnoreCase)
                ? "UIプレビューデータ"
                : _logReader.LastLogStatus;
            _status.Text = $"ルーム: {(string.IsNullOrWhiteSpace(_logInfo.RoomName) ? "(不明)" : _logInfo.RoomName)} / インスタンス内ユーザー: {displayLogUserCount} / 読み取り目標: {(_state.ReadTargetEntries > 0 ? _state.ReadTargetEntries : GetRecentReadTargetEntries())} / OCR行数: {_state.RecentLines.Count} / 一致済み: {resolvedLogUserCount} / 確認候補: {candidates.Count}\r\n{_state.LastOcrStatus} / {logStatus} / ログ: {_logInfo.SourceFile}";
        }
        catch (Exception ex)
        {
            _app.DebugLog.Write($"Update view failed: {ex}");
            _status.Text = $"エラー: {ex.Message}";
        }
    }

    private List<string> RefreshCandidates(string reason)
    {
        var candidates = _state.GetDiffCandidates(_logInfo.Users).ToList();
        _state.LastCandidateStatus = $"確認候補を再計算しました: {DateTime.Now:HH:mm:ss} ({reason})";
        SetRows(_candidateBox, GetCandidateDebugEntries(candidates));
        return candidates;
    }

    private List<string> ClearCandidates(string reason)
    {
        _state.LastCandidateStatus = $"確認候補は再計算していません: {reason}";
        SetRows(_candidateBox, GetCandidateDebugEntries([]));
        return [];
    }

    private IReadOnlyList<RowEntry> GetLogDisplayEntries()
    {
        var entries = new List<RowEntry>();
        var looseMatches = _state.GetOptionalLoosePostOcrMatches(_logInfo.Users);
        foreach (var user in GetAllUsersForDisplay())
        {
            var resolution = GetLogUserDisplayResolution(user, looseMatches);
            if (_state.HideMatchedPairs && resolution.IsResolved)
            {
                continue;
            }

            if (resolution.Kind == "base" && resolution.Match != null)
            {
                var match = resolution.Match;
                entries.Add(new RowEntry(["=", user.DisplayName, $"#{match.DisplayIndex} {match.Line}", $"{FormatReasonShort(match.Reason)} {match.Score:n2}"], _colorMatched));
            }
            else if (resolution.Kind == "loose" && resolution.Match != null)
            {
                var loose = resolution.Match;
                entries.Add(new RowEntry(["~", user.DisplayName, $"#{loose.DisplayIndex} {loose.Line}", $"{FormatReasonShort(loose.Reason)} {loose.Score:n2}"], _colorLoose));
            }
            else if (resolution.Kind == "settings")
            {
                entries.Add(new RowEntry(["=", user.DisplayName, "", "settings.json登録済み"], _colorMatched));
            }
            else
            {
                entries.Add(new RowEntry(["-", user.DisplayName, "", "OCR側になし"], _colorMissing));
            }
        }
        return entries;
    }

    private IReadOnlyList<RowEntry> GetOcrDisplayEntries()
    {
        var entries = new List<RowEntry>();
        var looseMatches = _state.GetOptionalLoosePostOcrMatches(_logInfo.Users);
        foreach (var line in _state.SortRecentLines(_state.RecentLines))
        {
            var displayNumber = _state.GetDisplayNumber(line);
            var numberText = displayNumber == int.MaxValue ? "?" : displayNumber.ToString();
            var lineKey = NameMatching.NormalizeName(line);
            var baseMatch = _state.GetLineMatch(line);
            var loose = looseMatches.Details.TryGetValue(lineKey, out var looseValue) ? looseValue : null;
            if (_state.HideMatchedPairs && (baseMatch != null || loose != null))
            {
                continue;
            }

            var isExtraRead = TestIsExtraRecentReadLine(displayNumber);
            if (baseMatch != null)
            {
                entries.Add(new RowEntry([numberText, line, baseMatch.DisplayName, $"{FormatReasonShort(baseMatch.Reason)} {baseMatch.Score:n2}"], isExtraRead ? _colorExtra : _colorMatched));
            }
            else if (loose != null)
            {
                entries.Add(new RowEntry([numberText, line, loose.DisplayName, $"{FormatReasonShort(loose.Reason)} {loose.Score:n2}"], isExtraRead ? _colorExtra : _colorLoose));
            }
            else
            {
                entries.Add(new RowEntry([numberText, line, "", isExtraRead ? "追加読み取り" : "確認候補"], isExtraRead ? _colorExtra : _colorCandidate));
            }
        }
        return entries;
    }

    private IReadOnlyList<RowEntry> GetCandidateDebugEntries(IReadOnlyList<string> candidates)
    {
        var entries = new List<RowEntry>
        {
            new(["状態", "", _state.LastCandidateStatus, ""], _colorMuted),
            new(["候補", "", "", ""], _colorText)
        };
        foreach (var line in candidates)
        {
            var best = NameMatching.GetBestKnownUserMatch(line, _logInfo.Users);
            entries.Add(new RowEntry(["!", $"#{_state.GetDisplayNumber(line)}", line, $"最良 {best.Score:n2} {FormatReasonShort(best.Reason)}"], _colorCandidate));
        }
        if (candidates.Count == 0)
        {
            entries.Add(new RowEntry(["", "", "(なし)", ""], _colorMuted));
        }

        entries.Add(new RowEntry(["", "", "", ""], _colorMuted));
        entries.Add(new RowEntry(["採用外", "", "", ""], _colorText));
        foreach (var item in _state.DiscardedLines)
        {
            var indexLabel = item.DisplayIndex > 0 ? $"#{item.DisplayIndex}" : "#?";
            entries.Add(new RowEntry(["x", indexLabel, item.Cleaned, $"p{item.Page} {FormatReasonShort(item.Reason)}"], _colorMuted));
        }
        if (_state.DiscardedLines.Count == 0)
        {
            entries.Add(new RowEntry(["", "", "(なし)", ""], _colorMuted));
        }
        return entries;
    }

    private LogResolution GetLogUserDisplayResolution(KnownUser user, LooseMatchSet looseMatches)
    {
        if (user.SettingsRegistered)
        {
            return new LogResolution("settings", true, null);
        }
        foreach (var match in _state.RecentLineMatches.Values)
        {
            if (string.Equals(match.UserId, user.UserId, StringComparison.OrdinalIgnoreCase))
            {
                return new LogResolution("base", true, match);
            }
        }
        if (looseMatches.UserIds.Contains(user.UserId))
        {
            var match = looseMatches.Details.Values.FirstOrDefault(m => string.Equals(m.UserId, user.UserId, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                return new LogResolution("loose", true, match);
            }
        }
        return new LogResolution("missing", false, null);
    }

    private int GetResolvedCurrentUserDisplayCount()
    {
        var loose = _state.GetOptionalLoosePostOcrMatches(_logInfo.Users);
        return GetAllUsersForDisplay().Count(user => GetLogUserDisplayResolution(user, loose).IsResolved);
    }

    private List<KnownUser> GetAllUsersForDisplay()
    {
        return _logInfo.IgnoredUsers
            .Concat(_logInfo.Users)
            .GroupBy(u => !string.IsNullOrWhiteSpace(u.UserId) ? "id:" + u.UserId : "name:" + NameMatching.NormalizeName(u.DisplayName), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(u => u.DisplayName, StringComparer.CurrentCulture)
            .ToList();
    }

    private int GetRecentReadTargetEntries()
    {
        var otherUserCount = Math.Max(0, _logInfo.Users.Count - 1);
        return otherUserCount > 0 ? otherUserCount + ExtraRecentReadEntries : ExtraRecentReadEntries;
    }

    private bool TestIsExtraRecentReadLine(int displayNumber)
    {
        if (displayNumber <= 0 || _logInfo.Users.Count <= 0) return false;
        var otherUserCount = Math.Max(0, _logInfo.Users.Count - 1);
        return displayNumber > otherUserCount && displayNumber <= GetRecentReadTargetEntries();
    }

    private void LoadSettings()
    {
        var settings = _app.SettingsStore.Load();
        _lastCaptureRect = settings.RecentOcrRectangle;
        _state.EnableLoosePostOcrMatching = settings.EnableLoosePostOcrMatching;
        SetLooseMatchCheckedSilently(_state.EnableLoosePostOcrMatching);
    }

    private void LoadPreviewData()
    {
        _state.Clear();
        _state.EnableLoosePostOcrMatching = true;
        SetLooseMatchCheckedSilently(true);
        _logInfo = new LogInfo(
            "プレビューインスタンス",
            "preview-world",
            "ui-preview",
            [
                new("サンプルユーザー01", "usr_preview_00000000-0000-0000-0000-000000000001"),
                new("サンプルユーザー02", "usr_preview_00000000-0000-0000-0000-000000000002"),
                new("サンプルユーザー03", "usr_preview_00000000-0000-0000-0000-000000000003"),
                new("サンプルユーザー04", "usr_preview_00000000-0000-0000-0000-000000000004"),
                new("サンプルユーザー05", "usr_preview_00000000-0000-0000-0000-000000000005")
            ],
            [new("サンプル除外ユーザー", "usr_preview_00000000-0000-0000-0000-000000000000", true)]);
        _state.ReadTargetEntries = 8;
        _state.LastOcrStatus = "プレビュー: 元キャプチャを使用（前処理失敗）; 解析行 6; 採用しなかったOCR行を表示中。";
        _state.LastOcrImageSource = "元キャプチャ（前処理失敗）";
        _state.AddRecentLine("サンプルユーザー01", 1);
        _state.AddRecentLine("サンプル ユーザー 02", 2);
        _state.AddRecentLine("サンプルユーザー03", 3);
        _state.AddRecentLine("サンプルユーザー05", 4);
        _state.AddRecentLine("サンプル候補ユーザー", 6);
        _state.AddDiscarded(new OcrDiscardedLine("structured-line", 1, "Online", "Online", "online", "ignored_status_or_ui:online", 5));
        _state.AddDiscarded(new OcrDiscardedLine("structured-slot", 1, "サンプル長文OCRテキストが長すぎる例", "サンプル長文OCRテキストが長すぎる例", "サンプル長文ocrテキストが長すぎる例", "combined_too_long", 7));
        _state.ResolveMatches(_logInfo.Users, _app.DebugLog, "ui-preview");
    }

    private void SetLooseMatchCheckedSilently(bool checkedValue)
    {
        var previous = _suppressSettingEvents;
        _suppressSettingEvents = true;
        try
        {
            _looseMatch.Checked = checkedValue;
        }
        finally
        {
            _suppressSettingEvents = previous;
        }
    }

    private void WriteDiagnosticSnapshot(string reason)
    {
        try
        {
            var candidates = _state.GetDiffCandidates(_logInfo.Users);
            var snapshot = new
            {
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                Reason = reason,
                LogStatus = _logReader.LastLogStatus,
                OcrStatus = _state.LastOcrStatus,
                LoosePostOcrMatching = _state.EnableLoosePostOcrMatching,
                ReadTargetEntries = _state.ReadTargetEntries,
                Summary = new
                {
                    CurrentUserCount = _logInfo.Users.Count,
                    TotalOcrLines = _state.RecentLines.Count,
                    BaseMatchedLines = _state.RecentResolvedUserIds.Count,
                    CandidateCount = candidates.Count,
                    DiscardedCount = _state.DiscardedLines.Count
                },
                UnmatchedOcrCases = candidates.Select(line => new
                {
                    DisplayIndex = _state.GetDisplayNumber(line),
                    Text = line,
                    Normalized = NameMatching.NormalizeName(line),
                    LooseNormalized = NameMatching.NormalizeNameLoose(line),
                    BestBaseMatch = NameMatching.GetBestKnownUserMatch(line, _logInfo.Users)
                }),
                DiscardedOcrLines = _state.DiscardedLines,
                UnmatchedLogUsers = _logInfo.Users.Where(u => !_state.RecentResolvedUserIds.Contains(u.UserId)).ToList()
            };
            File.WriteAllText(_app.DebugLog.DiagnosticPath, JsonSerializer.Serialize(snapshot, JsonOptions.Indented));
        }
        catch (Exception ex)
        {
            _app.DebugLog.Write($"Diagnostic snapshot failed: {ex.Message}");
        }
    }

    private static string FormatReasonShort(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return string.Empty;
        if (reason.StartsWith("ignored_status_or_ui", StringComparison.Ordinal) || reason.StartsWith("ignored_ui_word", StringComparison.Ordinal)) return "UI除外";
        return reason switch
        {
            "exact" => "完全一致",
            "contains" => "包含",
            "normalized_distance" => "距離一致",
            "loose_exact" => "ゆるい完全一致",
            "loose_contains" => "ゆるい包含",
            "loose_distance" => "ゆるい距離一致",
            "shared_latin_digit_fragment" => "共通断片",
            "below_threshold" => "しきい値未満",
            "loose_below_threshold" => "ゆるい照合未満",
            "combined_too_long" => "長すぎ",
            "combined_too_short" => "短すぎ",
            "normalized_too_short" => "正規化後短すぎ",
            "outside_name_band" => "名前範囲外",
            "too_short" => "短すぎ",
            "too_long" => "長すぎ",
            _ => reason
        };
    }

    private void AddLabel(string text, int left, int top, int width)
    {
        var label = new Label { Text = text, Left = left, Top = top, Width = width };
        Controls.Add(label);
    }

    private void ConfigureListView(ListView box, int left, int top, int width, int height, (string Title, int Width)[] columns)
    {
        box.SetBounds(left, top, width, height);
        box.View = View.Details;
        box.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        box.FullRowSelect = true;
        box.HideSelection = false;
        box.MultiSelect = false;
        box.GridLines = false;
        box.Font = new Font("Meiryo UI", 9);
        box.BorderStyle = BorderStyle.FixedSingle;
        box.BackColor = Color.White;
        foreach (var column in columns)
        {
            box.Columns.Add(column.Title, column.Width);
        }
        Controls.Add(box);
    }

    private void SetRows(ListView box, IReadOnlyList<RowEntry> entries)
    {
        box.BeginUpdate();
        try
        {
            box.Items.Clear();
            if (entries.Count == 0)
            {
                var item = new ListViewItem("(なし)") { ForeColor = _colorMuted };
                box.Items.Add(item);
                return;
            }

            foreach (var entry in entries)
            {
                var item = new ListViewItem(entry.Cells[0]) { ForeColor = entry.Color };
                for (var i = 1; i < entry.Cells.Length; i++)
                {
                    item.SubItems.Add(entry.Cells[i]);
                }
                box.Items.Add(item);
            }
        }
        finally
        {
            box.EndUpdate();
        }
    }

    private static IReadOnlyList<object> GetListViewRows(ListView box)
    {
        return box.Items.Cast<ListViewItem>()
            .Select(item => new
            {
                Cells = item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(sub => sub.Text).ToArray(),
                Color = item.ForeColor.Name
            })
            .Cast<object>()
            .ToList();
    }

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { File.Delete(path); } catch { }
    }

    private sealed record RowEntry(string[] Cells, Color Color);
    private sealed record LogResolution(string Kind, bool IsResolved, OcrMatch? Match);
}

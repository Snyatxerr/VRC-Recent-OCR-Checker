using System.Drawing;
using System.Text.Json;

namespace VrcRecentOcrChecker;

internal static class SelfTest
{
    public static int Run(ToolAppContext app)
    {
        var results = new Dictionary<string, object?>
        {
            ["NameMatchSelfTest"] = NameMatching.GetNameMatchScore("サンプルユーザー01", "サンプルユーザー01").IsMatch,
            ["NameMatchJapaneseSpacingSelfTest"] = NameMatching.GetNameMatchScore("サンプル ユーザー 02", "サンプルユーザー02").IsMatch,
            ["NameMatchLatinSpacingSelfTest"] = NameMatching.GetNameMatchScore("sample03", "s a m p l e 0 3").IsMatch,
            ["SettingsPathConfigured"] = !string.IsNullOrWhiteSpace(app.SettingsPath),
            ["TempDirectoryConfigured"] = !string.IsNullOrWhiteSpace(app.TempDirectory),
            ["LogDirectory"] = "isolated-self-test-directory"
        };

        var settings = app.SettingsStore.Load();
        results["SettingsReadSelfTest"] = settings.SettingsVersion >= 1;
        results["RecentOcrRectangleReadable"] = settings.RecentOcrRectangle == null || (settings.RecentOcrRectangle.Value.Width > 0 && settings.RecentOcrRectangle.Value.Height > 0);
        var ocrSelfTest = RunOcrSelfTest(app);
        results["OcrEngineAvailable"] = ocrSelfTest.Available;
        results["OcrLanguage"] = ocrSelfTest.Language;
        results["OcrSelfTestText"] = ocrSelfTest.Text;
        results["OcrSelfTest"] = ocrSelfTest.Available && ocrSelfTest.Text.Contains("TEST", StringComparison.OrdinalIgnoreCase);

        var users = new List<KnownUser>
        {
            new("サンプルユーザー01", "usr_preview_00000000-0000-0000-0000-000000000001"),
            new("サンプルユーザー02", "usr_preview_00000000-0000-0000-0000-000000000002"),
            new("サンプルユーザー03", "usr_preview_00000000-0000-0000-0000-000000000003"),
            new("サンプルユーザー04", "usr_preview_00000000-0000-0000-0000-000000000004"),
            new("サンプルユーザー05", "usr_preview_00000000-0000-0000-0000-000000000005"),
            new("サンプルユーザー06", "usr_preview_00000000-0000-0000-0000-000000000006"),
            new("サンプルユーザー07", "usr_preview_00000000-0000-0000-0000-000000000007")
        };

        var state = new RecentOcrState { EnableLoosePostOcrMatching = false };
        state.AddRecentLine("サンプルユーザー01", 1);
        state.AddRecentLine("サンプル ユーザー 02", 2);
        state.AddRecentLine("サンプルユーザー03", 3);
        state.AddRecentLine("サンプルユーザー04", 4);
        state.AddRecentLine("サンプルユーザー06", 5);
        state.AddRecentLine("サンプルユーザー07", 6);
        state.ResolveMatches(users, app.DebugLog, "selftest");

        var candidates = state.GetDiffCandidates(users);
        results["PostProcessSelfTestLines"] = state.RecentLines.Count;
        results["PostProcessSelfTestCandidates"] = candidates.Count;
        results["PostProcessSelfTest"] = state.RecentResolvedUserIds.Count == 6 && candidates.Count == 0;
        results["BipartiteMatchSelfTest"] =
            state.GetLineMatch("サンプルユーザー06")?.DisplayName == "サンプルユーザー06" &&
            state.GetLineMatch("サンプルユーザー07")?.DisplayName == "サンプルユーザー07";

        var looseState = new RecentOcrState { EnableLoosePostOcrMatching = true };
        looseState.AddRecentLine("サンプルユーザー01 追加文字", 1);
        looseState.ResolveMatches(users, app.DebugLog, "selftest-loose");
        results["LoosePostOcrSelfTest"] = looseState.GetDiffCandidates(users).Count == 0;

        // Never inspect the user's real VRChat log directory during self-test.
        // This keeps the command deterministic and prevents names, locations,
        // or machine paths from appearing in test output.
        var selfTestLogDirectory = Path.Combine(app.TempDirectory, "self-test-no-real-logs");
        Directory.CreateDirectory(selfTestLogDirectory);
        try
        {
            var selfTestApp = new ToolAppContext
            {
                ToolRoot = app.ToolRoot,
                SettingsPath = app.SettingsPath,
                TempDirectory = app.TempDirectory,
                VrChatLogDirectory = selfTestLogDirectory,
                SettingsStore = app.SettingsStore,
                DebugLog = app.DebugLog
            };
            var logReader = new VrChatLogReader(selfTestApp);
            var logInfo = logReader.Parse(force: true);
            results["LastLogStatus"] = logReader.LastLogStatus;
            results["RoomName"] = logInfo.RoomName;
            results["Location"] = logInfo.Location;
            results["UserCount"] = logInfo.Users.Count;
            results["UsersPreview"] = string.Join(", ", logInfo.Users.Take(5).Select(u => u.DisplayName));
            results["SourceFile"] = string.IsNullOrWhiteSpace(logInfo.SourceFile) ? string.Empty : Path.GetFileName(logInfo.SourceFile);
        }
        finally
        {
            try
            {
                Directory.Delete(selfTestLogDirectory, recursive: true);
            }
            catch
            {
                // Self-test cleanup must not hide the test result.
            }
        }

        var allPassed = results
            .Where(p => p.Key.EndsWith("SelfTest", StringComparison.Ordinal))
            .All(p => p.Value is true);

        Console.WriteLine(JsonSerializer.Serialize(results, JsonOptions.Indented));
        return allPassed ? 0 : 1;
    }

    private static (bool Available, string Language, string Text) RunOcrSelfTest(ToolAppContext app)
    {
        var imagePath = Path.Combine(app.TempDirectory, "csharp-ocr-selftest.png");
        OcrPipeline? pipeline = null;
        try
        {
            Directory.CreateDirectory(app.TempDirectory);
            using (var bitmap = new Bitmap(420, 120))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var font = new Font("Arial", 36, FontStyle.Bold))
            {
                graphics.Clear(Color.White);
                graphics.DrawString("TEST 123", font, Brushes.Black, new PointF(24, 30));
                bitmap.Save(imagePath);
            }

            var state = new RecentOcrState();
            pipeline = new OcrPipeline(app, state);
            var result = pipeline.InvokeWindowsOcr(imagePath);
            return (true, result.EngineLanguage, result.Text);
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
        finally
        {
            try { File.Delete(imagePath); } catch { }
            pipeline?.CleanupTemporaryFiles();
        }
    }
}

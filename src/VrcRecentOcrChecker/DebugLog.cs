using System.Text;

namespace VrcRecentOcrChecker;

internal sealed class DebugLog
{
    private readonly string _tempDirectory;
    private readonly object _gate = new();

    public DebugLog(string tempDirectory)
    {
        _tempDirectory = tempDirectory;
    }

    public string SessionId { get; private set; } = DateTime.Now.ToString("yyyyMMdd-HHmmss");
    public string DiagnosticPath => Path.Combine(_tempDirectory, $"ocr-diagnostic-{SessionId}.json");
    public string LogPath => Path.Combine(_tempDirectory, $"ocr-debug-{SessionId}.log");

    public void StartSession()
    {
        SessionId = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        Write("Debug session started.");
    }

    public void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(_tempDirectory);
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";
            lock (_gate)
            {
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Debug logging must not break the user workflow.
        }
    }
}

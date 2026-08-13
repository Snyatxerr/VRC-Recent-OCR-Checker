namespace VrcRecentOcrChecker;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var app = AppContextFactory.Create(args);
        if (args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-SelfTest", StringComparison.OrdinalIgnoreCase)))
        {
            return SelfTest.Run(app);
        }

        var previewPath = CommandLine.GetOption(args, "--ui-preview-path") ?? CommandLine.GetOption(args, "-UiPreviewPath");

        if (!string.IsNullOrWhiteSpace(previewPath))
        {
            using var form = new MainForm(app, previewPath);
            form.Show();
            Application.DoEvents();
            form.RenderPreview(previewPath);
            return 0;
        }

        Application.Run(new MainForm(app));
        return 0;
    }
}

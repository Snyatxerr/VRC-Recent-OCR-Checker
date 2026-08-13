using System.Drawing;

namespace VrcRecentOcrChecker;

internal static class OcrAreaSelection
{
    public static Rectangle? RequestConfirmedRectangle(Form mainForm, OcrPipeline pipeline, ToolAppContext app)
    {
        while (true)
        {
            var previousState = mainForm.WindowState;
            mainForm.WindowState = FormWindowState.Minimized;
            Application.DoEvents();
            Thread.Sleep(300);

            Rectangle? rect = null;
            OcrAreaCheckResult? checkResult = null;
            try
            {
                rect = ScreenRectangleSelector.SelectRectangle();
                if (rect == null)
                {
                    app.DebugLog.Write("OCR area selection cancelled before check.");
                    return null;
                }

                app.DebugLog.Write($"OCR area check selected rectangle X={rect.Value.X}, Y={rect.Value.Y}, W={rect.Value.Width}, H={rect.Value.Height}");
                checkResult = pipeline.InvokeOcrAreaCheck(rect.Value);
            }
            catch (Exception ex)
            {
                mainForm.WindowState = previousState;
                Application.DoEvents();
                app.DebugLog.Write($"OCR area check failed: {ex}");
                var retryAfterError = MessageBox.Show(
                    $"OCR範囲の確認に失敗しました。\r\n{ex.Message}\r\n\r\n範囲選択をやり直しますか？",
                    "OCR範囲の確認結果",
                    MessageBoxButtons.RetryCancel,
                    MessageBoxIcon.Error);
                if (retryAfterError == DialogResult.Retry)
                {
                    continue;
                }
                return null;
            }
            finally
            {
                mainForm.WindowState = previousState;
                Application.DoEvents();
            }

            var decision = OcrAreaCheckDialog.Show(mainForm, checkResult, rect.Value);
            if (decision == DialogResult.OK)
            {
                app.SettingsStore.SaveRectangleOnly(rect.Value);
                app.DebugLog.Write($"OCR area accepted and saved. AcceptedLines={checkResult.AcceptedLineCount}, DiscardedLines={checkResult.DiscardedLineCount}, Rect={rect.Value}");
                return rect.Value;
            }
            if (decision == DialogResult.Retry)
            {
                app.DebugLog.Write("OCR area check retry requested.");
                continue;
            }

            app.DebugLog.Write("OCR area check cancelled.");
            return null;
        }
    }
}

internal sealed class ScreenRectangleSelector : Form
{
    private bool _dragging;
    private Point _start = Point.Empty;
    private Point _end = Point.Empty;
    private Rectangle? _result;
    private bool _cancelled;
    private readonly Rectangle _bounds;

    private ScreenRectangleSelector()
    {
        _bounds = SystemInformation.VirtualScreen;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = _bounds;
        TopMost = true;
        BackColor = Color.Black;
        Opacity = 0.22;
        Cursor = Cursors.Cross;
        KeyPreview = true;

        var label = new Label
        {
            AutoSize = true,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(160, 0, 0, 0),
            Text = "最近会ったユーザー一覧の範囲を選択してください。Escでキャンセルできます。",
            Location = new Point(20, 20),
            Font = new Font("Meiryo UI", 14)
        };
        Controls.Add(label);
    }

    public static Rectangle? SelectRectangle()
    {
        using var form = new ScreenRectangleSelector();
        form.ShowDialog();
        return form._cancelled ? null : form._result;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            _cancelled = true;
            Close();
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _dragging = true;
        _start = e.Location;
        _end = e.Location;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging)
        {
            _end = e.Location;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _end = e.Location;
        var x1 = Math.Min(_start.X, _end.X) + _bounds.X;
        var y1 = Math.Min(_start.Y, _end.Y) + _bounds.Y;
        var x2 = Math.Max(_start.X, _end.X) + _bounds.X;
        var y2 = Math.Max(_start.Y, _end.Y) + _bounds.Y;
        if (x2 - x1 >= 20 && y2 - y1 >= 20)
        {
            _result = new Rectangle(x1, y1, x2 - x1, y2 - y1);
        }
        Close();
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_start == Point.Empty) return;
        var x = Math.Min(_start.X, _end.X);
        var y = Math.Min(_start.Y, _end.Y);
        var w = Math.Abs(_start.X - _end.X);
        var h = Math.Abs(_start.Y - _end.Y);
        using var pen = new Pen(Color.Lime, 3);
        e.Graphics.DrawRectangle(pen, x, y, w, h);
        base.OnPaint(e);
    }
}

internal static class OcrAreaCheckDialog
{
    public static DialogResult Show(IWin32Window owner, OcrAreaCheckResult checkResult, Rectangle rectangle)
    {
        using var dialog = new Form
        {
            Text = "OCR範囲の確認結果",
            Width = 560,
            Height = 430,
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Meiryo UI", 9),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false
        };

        var summary = new Label
        {
            Left = 12,
            Top = 12,
            Width = 520,
            Height = 72,
            Text = $"選択範囲: X={rectangle.X}, Y={rectangle.Y}, W={rectangle.Width}, H={rectangle.Height}\r\n採用行数: {checkResult.AcceptedLineCount}\r\n破棄行数: {checkResult.DiscardedLineCount}\r\nこの範囲を保存して使用しますか？"
        };
        dialog.Controls.Add(summary);

        var sampleText = checkResult.SampleLines.Count > 0
            ? string.Join(Environment.NewLine, checkResult.SampleLines)
            : "(なし)";

        var details = new TextBox
        {
            Left = 12,
            Top = 92,
            Width = 520,
            Height = 240,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Text = $"OCR元画像: {checkResult.OcrSource}\r\n生文字数: {checkResult.RawCharCount}\r\n構造化OCR行数: {checkResult.StructuredLineCount}\r\n画像: {checkResult.ImageWidth}x{checkResult.ImageHeight}\r\n\r\nサンプル:\r\n{sampleText}"
        };
        dialog.Controls.Add(details);

        var accept = new Button { Text = "この範囲を使う", Left = 236, Top = 346, Width = 104, Height = 30, DialogResult = DialogResult.OK };
        var retry = new Button { Text = "選び直す", Left = 346, Top = 346, Width = 90, Height = 30, DialogResult = DialogResult.Retry };
        var cancel = new Button { Text = "キャンセル", Left = 442, Top = 346, Width = 90, Height = 30, DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange([accept, retry, cancel]);
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;

        return dialog.ShowDialog(owner);
    }
}

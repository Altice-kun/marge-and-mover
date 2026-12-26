using System.Diagnostics;
using System.Drawing.Imaging;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using Tesseract;
using DrawingImageFormat = System.Drawing.Imaging.ImageFormat;

namespace MaruMover;

internal sealed class UtilityToolsForm : Form
{
    private MMDevice? audioDevice;
    private readonly FlowLayoutPanel volumePanel = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly TextBox ocrText = new() { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 10F), WordWrap = false };
    private readonly Button ocrRunButton = new() { Text = "範囲を選択してOCR", AutoSize = true, Padding = new Padding(12, 7, 12, 7) };
    private readonly Label ocrStatus = new() { AutoSize = true, Text = "範囲を選択すると日本語・英語を認識します。", Padding = new Padding(4, 8, 4, 4) };
    private readonly Label pickedColor = new() { AutoSize = true, Padding = new Padding(8), Text = "画面上をクリックして色を取得" };
    private readonly ListView windowList = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false };
    private readonly TextBox networkOutput = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both };
    private readonly string settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaruMover");
    private bool sleepEnabled;
    private readonly System.Windows.Forms.Timer sleepTimer = new() { Interval = 1000 };
    private DateTime sleepUntilUtc;
    private readonly NumericUpDown sleepMinutes = new() { Minimum = 1, Maximum = 1440, Value = 30, Width = 90 };
    private readonly Label sleepRemaining = new() { AutoSize = true, Text = "タイマー未設定" };

    public UtilityToolsForm()
    {
        Text = "まとめるくんと移すくん - 設定・ツール";
        Width = 1000; Height = 760; MinimumSize = new Size(680, 500);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(246, 248, 251);
        BuildUi();
        sleepTimer.Tick += (_, _) => UpdateSleepTimer();
        FormClosing += (_, _) => { sleepTimer.Stop(); SetSleepInhibition(false); };
        RefreshVolumeSessions();
        RefreshWindows();
    }

    private void BuildUi()
    {
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Appearance = TabAppearance.FlatButtons,
            SizeMode = TabSizeMode.Fixed,
            ItemSize = new Size(1, 1),
            Padding = new Point(0, 0)
        };
        tabs.TabPages.Add(BuildDownloadsTab());
        tabs.TabPages.Add(BuildImageTab());
        tabs.TabPages.Add(BuildColorTab());
        tabs.TabPages.Add(BuildSleepTab());
        tabs.TabPages.Add(BuildOcrTab());
        tabs.TabPages.Add(BuildTopTab());
        tabs.TabPages.Add(BuildVolumeTab());
        tabs.TabPages.Add(BuildNetworkTab());
        using (var extra = new ExtraToolsForm()) extra.AppendTabsTo(tabs);

        var selector = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            IntegralHeight = false,
            DropDownHeight = 420,
            Font = new Font("Segoe UI", 10F),
            Margin = new Padding(8, 2, 8, 2)
        };
        foreach (TabPage page in tabs.TabPages)
            selector.Items.Add(page.Text);
        selector.SelectedIndexChanged += (_, _) =>
        {
            if (selector.SelectedIndex >= 0 && selector.SelectedIndex < tabs.TabPages.Count)
                tabs.SelectedIndex = selector.SelectedIndex;
        };
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (selector.SelectedIndex != tabs.SelectedIndex)
                selector.SelectedIndex = tabs.SelectedIndex;
        };
        if (tabs.TabPages.Count > 0)
            selector.SelectedIndex = 0;

        var selectorPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 58,
            Padding = new Padding(12, 9, 12, 9),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.FromArgb(246, 248, 251)
        };
        selectorPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        selectorPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var selectorLabel = new Label
        {
            Text = "便利ツール",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };
        selectorPanel.Controls.Add(selectorLabel, 0, 0);
        selectorPanel.Controls.Add(selector, 1, 0);

        var layout = new Panel { Dock = DockStyle.Fill };
        layout.Controls.Add(tabs);
        layout.Controls.Add(selectorPanel);
        Controls.Add(layout);
    }

    private static TabPage Page(string title) => new(title) { Padding = new Padding(12), AutoScroll = true, BackColor = Color.FromArgb(249, 250, 252) };
    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
    private static Button Btn(string text, Action action)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(9, 5, 9, 5) };
        b.Click += (_, _) => action();
        return b;
    }
    private static string PickFolder(string initial)
    {
        using var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(initial) ? initial : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        return d.ShowDialog() == DialogResult.OK ? d.SelectedPath : initial;
    }

    private readonly TextBox downloadFolder = new() { Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), Width = 380 };
    private TabPage BuildDownloadsTab()
    {
        var p = Page("ダウンロード自動仕分け");
        var f = Flow();
        f.Controls.Add(new Label { Text = "拡張子ごとにフォルダーへ移動します。", AutoSize = true });
        f.Controls.Add(downloadFolder);
        f.Controls.Add(Btn("参照", () => downloadFolder.Text = PickFolder(downloadFolder.Text)));
        f.Controls.Add(Btn("プレビュー", () => SortDownloads(true)));
        f.Controls.Add(Btn("仕分け実行", () => SortDownloads(false)));
        p.Controls.Add(f); return p;
    }
    private void SortDownloads(bool preview)
    {
        string root = downloadFolder.Text;
        if (!Directory.Exists(root)) { MessageBox.Show("フォルダーが存在しません。"); return; }
        var groups = Directory.EnumerateFiles(root).GroupBy(f => CategoryFor(Path.GetExtension(f))).Where(g => g.Key.Length > 0).ToArray();
        string report = string.Join(Environment.NewLine, groups.Select(g => $"{g.Key}: {g.Count()} 件"));
        if (preview) { MessageBox.Show(report.Length == 0 ? "対象ファイルはありません。" : report, "仕分けプレビュー"); return; }
        if (groups.Sum(g => g.Count()) == 0) return;
        if (MessageBox.Show(report + "\n\nこの内容で移動しますか？", "確認", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        int moved = 0, skipped = 0;
        foreach (var group in groups)
        {
            string dir = Path.Combine(root, group.Key); Directory.CreateDirectory(dir);
            foreach (string file in group)
            {
                string target = Path.Combine(dir, Path.GetFileName(file));
                try { if (File.Exists(target)) { skipped++; continue; } File.Move(file, target); moved++; } catch { skipped++; }
            }
        }
        MessageBox.Show($"移動: {moved} 件\nスキップ: {skipped} 件");
    }
    private static string CategoryFor(string ext) => ext.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" or ".tif" or ".tiff" or ".heic" => "画像",
        ".mp4" or ".mov" or ".avi" or ".mkv" or ".wmv" => "動画",
        ".mp3" or ".wav" or ".flac" or ".m4a" or ".aac" or ".ogg" => "音声",
        ".zip" or ".7z" or ".rar" or ".tar" or ".gz" => "圧縮ファイル",
        ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".md" or ".csv" => "ドキュメント",
        ".exe" or ".msi" or ".msix" or ".bat" or ".cmd" or ".ps1" => "プログラム",
        _ => ""
    };

    private readonly TextBox imageSource = new() { Text = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Width = 300 };
    private readonly TextBox imageOutput = new() { Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Resized"), Width = 300 };
    private readonly NumericUpDown imageWidth = new() { Minimum = 1, Maximum = 20000, Value = 1280, Width = 90 };
    private readonly NumericUpDown imageHeight = new() { Minimum = 1, Maximum = 20000, Value = 720, Width = 90 };
    private readonly ComboBox imageFormat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox keepRatio = new() { Text = "縦横比を維持", Checked = true, AutoSize = true };
    private TabPage BuildImageTab()
    {
        var p = Page("画像一括リサイズ・変換"); var f = Flow();
        imageFormat.Items.AddRange(new object[] { "元の形式", "PNG", "JPEG", "BMP" }); imageFormat.SelectedIndex = 0;
        f.Controls.Add(new Label { Text = "入力", AutoSize = true }); f.Controls.Add(imageSource); f.Controls.Add(Btn("参照", () => imageSource.Text = PickFolder(imageSource.Text)));
        f.Controls.Add(new Label { Text = "出力", AutoSize = true }); f.Controls.Add(imageOutput); f.Controls.Add(Btn("参照", () => imageOutput.Text = PickFolder(imageOutput.Text)));
        f.Controls.Add(new Label { Text = "幅", AutoSize = true }); f.Controls.Add(imageWidth);
        f.Controls.Add(new Label { Text = "高さ", AutoSize = true }); f.Controls.Add(imageHeight);
        f.Controls.Add(keepRatio); f.Controls.Add(imageFormat); f.Controls.Add(Btn("一括処理", ResizeImages));
        p.Controls.Add(f); return p;
    }
    private void ResizeImages()
    {
        if (!Directory.Exists(imageSource.Text)) { MessageBox.Show("入力フォルダーがありません。"); return; }
        string[] files = Directory.EnumerateFiles(imageSource.Text).Where(f => new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToArray();
        if (files.Length == 0) { MessageBox.Show("対応画像がありません。"); return; }
        if (Path.GetFullPath(imageSource.Text).TrimEnd('\\') == Path.GetFullPath(imageOutput.Text).TrimEnd('\\')) { MessageBox.Show("入力と出力は別フォルダーにしてください。"); return; }
        if (MessageBox.Show($"{files.Length} 枚を処理しますか？", "確認", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        Directory.CreateDirectory(imageOutput.Text); int ok = 0, fail = 0;
        foreach (string file in files)
        {
            try
            {
                using var original = Image.FromFile(file);
                int w = (int)imageWidth.Value, h = (int)imageHeight.Value;
                if (keepRatio.Checked) { double scale = Math.Min((double)w / original.Width, (double)h / original.Height); w = Math.Max(1, (int)(original.Width * scale)); h = Math.Max(1, (int)(original.Height * scale)); }
                using var bitmap = new Bitmap(w, h);
                using (var g = Graphics.FromImage(bitmap)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(original, 0, 0, w, h); }
                string ext = imageFormat.SelectedIndex switch { 1 => ".png", 2 => ".jpg", 3 => ".bmp", _ => Path.GetExtension(file) };
                DrawingImageFormat fmt = ext.ToLowerInvariant() switch { ".png" => DrawingImageFormat.Png, ".jpg" or ".jpeg" => DrawingImageFormat.Jpeg, ".bmp" => DrawingImageFormat.Bmp, ".gif" => DrawingImageFormat.Gif, ".tif" or ".tiff" => DrawingImageFormat.Tiff, _ => DrawingImageFormat.Png };
                string target = Path.Combine(imageOutput.Text, Path.GetFileNameWithoutExtension(file) + ext);
                if (File.Exists(target)) target = Path.Combine(imageOutput.Text, Path.GetFileNameWithoutExtension(file) + "-" + Guid.NewGuid().ToString("N")[..6] + ext);
                bitmap.Save(target, fmt); ok++;
            }
            catch { fail++; }
        }
        MessageBox.Show($"成功: {ok} 枚\n失敗: {fail} 枚", "画像処理完了");
    }

    private TabPage BuildColorTab()
    {
        var p = Page("スクリーンカラーピッカー"); var f = Flow();
        f.Controls.Add(pickedColor);
        f.Controls.Add(Btn("画面から色を取得（クリック）", PickScreenColor));
        f.Controls.Add(Btn("HEXをコピー", () => Clipboard.SetText(pickedColor.Tag as string ?? "#FFFFFF")));
        f.Controls.Add(new Label { Text = "画面全体を暗く表示します。色を取得したい位置をクリック、Escでキャンセルします。", AutoSize = true });
        p.Controls.Add(f); return p;
    }
    private void PickScreenColor()
    {
        using var overlay = new ScreenSelectionOverlay(false);
        if (overlay.ShowDialog(this) != DialogResult.OK || overlay.SelectedPoint is not Point point) return;
        try
        {
            using var bmp = new Bitmap(1, 1);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(point, Point.Empty, new Size(1, 1));
            Color c = bmp.GetPixel(0, 0);
            string hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            pickedColor.Text = $"{hex}  RGB({c.R}, {c.G}, {c.B})";
            pickedColor.Tag = hex;
            pickedColor.BackColor = c;
            pickedColor.ForeColor = c.GetBrightness() < .5 ? Color.White : Color.Black;
        }
        catch (Exception ex) { MessageBox.Show("画面色を取得できませんでした。\n" + ex.Message); }
    }

    private readonly CheckBox keepAwake = new() { Text = "スリープを一時的に抑止する", AutoSize = true };
    private readonly Label sleepState = new() { AutoSize = true, Text = "無効" };
    private TabPage BuildSleepTab()
    {
        var p = Page("一時スリープ抑止"); var f = Flow();
        f.Controls.Add(keepAwake); f.Controls.Add(sleepState);
        f.Controls.Add(new Label { Text = "指定時間だけスリープを抑止します。時間経過またはチェック解除で自動解除します。", AutoSize = true });
        var timerRow = Flow();
        timerRow.Controls.Add(new Label { Text = "抑止時間（分）", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        timerRow.Controls.Add(sleepMinutes);
        timerRow.Controls.Add(Btn("タイマー開始", () => StartSleepTimer()));
        timerRow.Controls.Add(Btn("タイマー解除", () => StopSleepTimer()));
        timerRow.Controls.Add(sleepRemaining);
        f.Controls.Add(timerRow);
        keepAwake.CheckedChanged += (_, _) => { if (keepAwake.Checked) SetSleepInhibition(true); else StopSleepTimer(); };
        p.Controls.Add(f); return p;
    }
    private void StartSleepTimer()
    {
        keepAwake.Checked = true;
        SetSleepInhibition(true);
        sleepUntilUtc = DateTime.UtcNow.AddMinutes((double)sleepMinutes.Value);
        sleepTimer.Start();
        UpdateSleepTimer();
    }
    private void StopSleepTimer()
    {
        sleepTimer.Stop();
        sleepUntilUtc = DateTime.MinValue;
        if (keepAwake.Checked) keepAwake.Checked = false;
        else SetSleepInhibition(false);
        sleepRemaining.Text = "タイマー未設定";
    }
    private void UpdateSleepTimer()
    {
        var remaining = sleepUntilUtc - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero) { StopSleepTimer(); sleepState.Text = "時間経過により解除"; return; }
        sleepRemaining.Text = $"残り {remaining:hh\\:mm\\:ss}";
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint SetThreadExecutionState(uint flags);
    private void SetSleepInhibition(bool enabled)
    {
        sleepEnabled = enabled;
        uint result = SetThreadExecutionState(enabled ? 0x80000002 : 0x80000000);
        sleepState.Text = result == 0 ? "設定失敗" : enabled ? "有効" : "無効";
    }

    private TabPage BuildOcrTab()
    {
        var p = Page("範囲選択OCR");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(4) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var f = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(2) };
        ocrRunButton.Click += async (_, _) => await CaptureAndRecognizeAsync();
        f.Controls.Add(ocrRunButton);
        f.Controls.Add(Btn("結果をコピー", () => { if (ocrText.Text.Length > 0) Clipboard.SetText(ocrText.Text); }));
        f.Controls.Add(Btn("結果を消去", () => ocrText.Clear()));
        layout.Controls.Add(f, 0, 0);
        layout.Controls.Add(ocrStatus, 0, 1);
        layout.Controls.Add(ocrText, 0, 2);
        p.Controls.Add(layout);
        return p;
    }
    private async Task CaptureAndRecognizeAsync()
    {
        using var overlay = new ScreenSelectionOverlay(true);
        if (overlay.ShowDialog(this) != DialogResult.OK || overlay.SelectedRectangle is not Rectangle rect) return;
        ocrRunButton.Enabled = false;
        ocrStatus.Text = "画像を取得しています...";
        try
        {
            byte[] imageData;
            using (var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(rect.Location, Point.Empty, rect.Size);
                using var encoded = new MemoryStream();
                bitmap.Save(encoded, DrawingImageFormat.Png);
                imageData = encoded.ToArray();
            }

            string tessdata = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "tessdata"));
            string japaneseData = Path.Combine(tessdata, "jpn.traineddata");
            string englishData = Path.Combine(tessdata, "eng.traineddata");
            if (!File.Exists(japaneseData) || !File.Exists(englishData))
                throw new FileNotFoundException($"OCR言語データが見つかりません。必要なファイル: {japaneseData} / {englishData}");

            ocrStatus.Text = "日本語・英語を認識しています...";
            string recognized = await Task.Run(() =>
            {
                using var engine = new TesseractEngine(tessdata, "jpn+eng", EngineMode.Default);
                using var pix = Pix.LoadFromMemory(imageData);
                using var ocrPage = engine.Process(pix);
                return ocrPage.GetText();
            });
            ocrText.Text = recognized;
            ocrStatus.Text = string.IsNullOrWhiteSpace(recognized) ? "文字を認識できませんでした。範囲を広げるか、画像を鮮明にしてください。" : "OCRが完了しました。";
        }
        catch (Exception ex)
        {
            ocrStatus.Text = "OCRに失敗しました。詳細は下のログを確認してください。";
            ocrText.Text = $"OCRに失敗しました。{Environment.NewLine}{ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{Environment.NewLine}{ex}";
        }
        finally { ocrRunButton.Enabled = true; }
    }

    private TabPage BuildTopTab()
    {
        var p = Page("指定ウィンドウの最前面固定");
        windowList.Columns.Add("ウィンドウ", 360); windowList.Columns.Add("プロセス", 180); windowList.Columns.Add("状態", 100);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var f = Flow();
        f.Controls.Add(Btn("ウィンドウ一覧を更新", RefreshWindows));
        f.Controls.Add(Btn("選択したウィンドウを最前面に固定", () => SetSelectedTopMost(true)));
        f.Controls.Add(Btn("選択したウィンドウの固定を解除", () => SetSelectedTopMost(false)));
        layout.Controls.Add(f, 0, 0); layout.Controls.Add(windowList, 0, 1); p.Controls.Add(layout); return p;
    }

    private sealed record WindowEntry(IntPtr Handle, string Title, string ProcessName);
    private readonly List<WindowEntry> windowEntries = new();
    private void RefreshWindows()
    {
        windowList.Items.Clear(); windowEntries.Clear();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || hwnd == Handle) return true;
            int len = Math.Clamp(GetWindowTextLength(hwnd), 0, 2048);
            if (len == 0) return true;
            var sb = new StringBuilder(len + 1); GetWindowText(hwnd, sb, sb.Capacity);
            string title = sb.ToString().Trim();
            if (title.Length == 0) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            string process = "不明";
            try { process = Process.GetProcessById((int)pid).ProcessName; } catch { }
            windowEntries.Add(new WindowEntry(hwnd, title, process));
            return true;
        }, IntPtr.Zero);
        foreach (var w in windowEntries)
            windowList.Items.Add(new ListViewItem(new[] { w.Title, w.ProcessName, IsTopMost(w.Handle) ? "固定中" : "" }));
    }
    private void SetSelectedTopMost(bool enabled)
    {
        if (windowList.SelectedIndices.Count == 0) { MessageBox.Show("対象ウィンドウを選択してください。"); return; }
        foreach (int index in windowList.SelectedIndices)
        {
            var w = windowEntries[index];
            if (IsWindow(w.Handle)) SetWindowPos(w.Handle, enabled ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        RefreshWindows();
    }
    private static bool IsTopMost(IntPtr hwnd) => (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
    private const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x00000008;
    private static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    private TabPage BuildVolumeTab()
    {
        var p = Page("Windowsアプリ別音量ミキサー");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var f = Flow();
        f.Controls.Add(Btn("音量セッションを更新", RefreshVolumeSessions));
        f.Controls.Add(new Label { Text = "Windowsのアプリ別音量セッションを直接変更します。", AutoSize = true });
        layout.Controls.Add(f, 0, 0); layout.Controls.Add(volumePanel, 0, 1); p.Controls.Add(layout); return p;
    }
    private void RefreshVolumeSessions()
    {
        volumePanel.Controls.Clear();
        try
        {
            audioDevice?.Dispose();
            using var enumerator = new MMDeviceEnumerator();
            audioDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var sessions = audioDevice.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                var session = sessions[i];
                uint pid = session.GetProcessID;
                string name;
                try { name = pid == 0 ? "システム音声" : Process.GetProcessById((int)pid).ProcessName; } catch { name = "終了済みアプリ"; }
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Width = 800, Padding = new Padding(3) };
                row.Controls.Add(new Label { Text = name, Width = 190, AutoEllipsis = true, Padding = new Padding(0, 7, 0, 0) });
                var slider = new TrackBar { Minimum = 0, Maximum = 100, Value = (int)Math.Round(session.SimpleAudioVolume.Volume * 100), TickFrequency = 10, Width = 330 };
                slider.Scroll += (_, _) => { try { session.SimpleAudioVolume.Volume = slider.Value / 100f; } catch { } };
                var mute = new CheckBox { Text = "ミュート", Checked = session.SimpleAudioVolume.Mute, AutoSize = true };
                mute.CheckedChanged += (_, _) => { try { session.SimpleAudioVolume.Mute = mute.Checked; } catch { } };
                row.Controls.Add(slider); row.Controls.Add(mute); volumePanel.Controls.Add(row);
            }
            if (sessions.Count == 0) volumePanel.Controls.Add(new Label { Text = "音声を再生しているアプリがありません。" });
        }
        catch (Exception ex) { MessageBox.Show("Windows音量セッションを取得できませんでした。\n" + ex.Message); }
    }

    private TabPage BuildNetworkTab()
    {
        var p = Page("ネットワーク速度・接続診断");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var f = Flow();
        f.Controls.Add(Btn("速度・Ping・阿部寛のホームページを測定", async () =>
        {
            using var loading = new NetworkLoadingForm();
            loading.Show(this);
            loading.SetStatus("測定を準備しています...");
            try
            {
                var progress = new Progress<string>(loading.SetStatus);
                networkOutput.Text = await RunNetworkDiagnosticsAsync(progress);
            }
            finally { loading.Close(); }
        }));
        f.Controls.Add(Btn("結果をコピー", () => { if (networkOutput.Text.Length > 0) Clipboard.SetText(networkOutput.Text); }));
        layout.Controls.Add(f, 0, 0); layout.Controls.Add(networkOutput, 0, 1); p.Controls.Add(layout); return p;
    }
    private static async Task<string> RunNetworkDiagnosticsAsync(IProgress<string>? progress = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== ネットワーク測定 ===").AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        using var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.None }) { Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            progress?.Report("ダウンロード速度を測定しています...");
            const int bytes = 8 * 1024 * 1024;
            var sw = Stopwatch.StartNew();
            using var response = await client.GetAsync($"https://speed.cloudflare.com/__down?bytes={bytes}", HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync();
            byte[] buffer = new byte[64 * 1024]; long received = 0; int read;
            while ((read = await stream.ReadAsync(buffer)) > 0) received += read;
            sw.Stop();
            sb.AppendLine($"ダウンロード: {received / 1024d / 1024d:0.00} MiB / {sw.Elapsed.TotalSeconds:0.00} 秒 / {received * 8d / sw.Elapsed.TotalSeconds / 1_000_000d:0.00} Mbps");
        }
        catch (Exception ex) { sb.AppendLine("ダウンロード測定失敗: " + ex.Message); }
        try
        {
            progress?.Report("アップロード速度を測定しています...");
            byte[] payload = new byte[2 * 1024 * 1024];
            Random.Shared.NextBytes(payload);
            var sw = Stopwatch.StartNew();
            using var content = new ByteArrayContent(payload);
            using var response = await client.PostAsync("https://speed.cloudflare.com/__up", content);
            response.EnsureSuccessStatusCode();
            sw.Stop();
            sb.AppendLine($"アップロード: {payload.Length / 1024d / 1024d:0.00} MiB / {sw.Elapsed.TotalSeconds:0.00} 秒 / {payload.Length * 8d / sw.Elapsed.TotalSeconds / 1_000_000d:0.00} Mbps");
        }
        catch (Exception ex) { sb.AppendLine("アップロード測定失敗: " + ex.Message); }
        try
        {
            progress?.Report("Ping（8.8.8.8）を測定しています...");
            using var ping = new Ping();
            var times = new List<long>();
            for (int i = 0; i < 4; i++) { var reply = await ping.SendPingAsync("8.8.8.8", 4000); if (reply.Status == IPStatus.Success) times.Add(reply.RoundtripTime); }
            sb.AppendLine(times.Count == 0 ? "Ping: 応答なし（ICMPが遮断されている可能性があります）" : $"Ping（8.8.8.8）: 平均 {times.Average():0.0} ms / 最小 {times.Min()} ms / 最大 {times.Max()} ms");
        }
        catch (Exception ex) { sb.AppendLine("Ping失敗: " + ex.Message); }
        progress?.Report("阿部寛のホームページへのHTTP応答を測定しています...");
        try
        {
            var sw = Stopwatch.StartNew();
            using var response = await client.GetAsync("http://abehiroshi.la.coocan.jp/", HttpCompletionOption.ResponseHeadersRead);
            sw.Stop();
            sb.AppendLine($"阿部寛のホームページ: HTTP {(int)response.StatusCode} / 応答時間 {sw.Elapsed.TotalMilliseconds:0} ms / {(response.RequestMessage?.RequestUri?.ToString() ?? "")}");
        }
        catch (Exception ex) { sb.AppendLine("阿部寛のホームページ測定失敗: " + ex.Message); }
        sb.AppendLine().AppendLine("※速度測定はCloudflareのテストサーバーを使用。PingはGoogle Public DNS（8.8.8.8）のICMP応答に依存します。");
        return sb.ToString();
    }

    private sealed class ScreenSelectionOverlay : Form
    {
        private readonly bool rectangleMode;
        private Point start, current;
        private bool dragging;
        public Point? SelectedPoint { get; private set; }
        public Rectangle? SelectedRectangle { get; private set; }
        public ScreenSelectionOverlay(bool rectangleMode)
        {
            this.rectangleMode = rectangleMode;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(28, 30, 36);
            Opacity = 1.0;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            try
            {
                var virtualScreen = SystemInformation.VirtualScreen;
                var desktop = new Bitmap(virtualScreen.Width, virtualScreen.Height, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(desktop))
                    graphics.CopyFromScreen(virtualScreen.Location, Point.Empty, virtualScreen.Size, CopyPixelOperation.SourceCopy);
                BackgroundImage = desktop;
                BackgroundImageLayout = ImageLayout.None;
            }
            catch (Exception ex) { CrashLogger.Write("OCR desktop capture", ex); }
            KeyPreview = true;
            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { start = e.Location; current = e.Location; dragging = true; Capture = true; } };
            MouseMove += (_, e) => { if (dragging) { current = e.Location; Invalidate(); } };
            MouseUp += (_, e) =>
            {
                if (!dragging || e.Button != MouseButtons.Left) return;
                current = e.Location; dragging = false; Capture = false;
                if (rectangleMode)
                {
                    var r = Normalize(start, current);
                    if (r.Width > 2 && r.Height > 2) { SelectedRectangle = new Rectangle(r.X + Bounds.X, r.Y + Bounds.Y, r.Width, r.Height); DialogResult = DialogResult.OK; Close(); }
                }
                else { SelectedPoint = new Point(e.X + Bounds.X, e.Y + Bounds.Y); DialogResult = DialogResult.OK; Close(); }
            };
            KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var shade = new SolidBrush(Color.FromArgb(105, 0, 0, 0)))
                e.Graphics.FillRectangle(shade, ClientRectangle);
            string instruction = rectangleMode ? "ドラッグしてOCRする範囲を選択  /  Escでキャンセル" : "色を取得する場所をクリック  /  Escでキャンセル";
            using var font = new Font("Segoe UI", 16, FontStyle.Bold);
            using var brush = new SolidBrush(Color.White);
            e.Graphics.DrawString(instruction, font, brush, 24, 24);
            if (dragging && rectangleMode)
            {
                var r = Normalize(start, current);
                using var pen = new Pen(Color.Lime, 2);
                e.Graphics.DrawRectangle(pen, r);
                using var fill = new SolidBrush(Color.FromArgb(35, Color.Lime));
                e.Graphics.FillRectangle(fill, r);
            }
        }
        private static Rectangle Normalize(Point a, Point b) => Rectangle.FromLTRB(Math.Min(a.X,b.X), Math.Min(a.Y,b.Y), Math.Max(a.X,b.X), Math.Max(a.Y,b.Y));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { sleepTimer.Stop(); sleepTimer.Dispose(); if (sleepEnabled) SetSleepInhibition(false); audioDevice?.Dispose(); audioDevice=null; }
        base.Dispose(disposing);
    }
}

internal sealed class NetworkLoadingForm : Form
{
    private readonly Label message = new() { Dock = DockStyle.Top, Height = 48, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(14, 8, 14, 4), Text = "ネットワークを測定しています..." };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Height = 8, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 28 };
    public NetworkLoadingForm()
    {
        Text = "ネットワーク測定"; FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; ControlBox = false;
        ClientSize = new Size(430, 86); BackColor = Color.FromArgb(248, 250, 253);
        Controls.Add(progress); Controls.Add(message);
    }
    public void SetStatus(string value)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), value); return; }
        message.Text = value;
    }
}

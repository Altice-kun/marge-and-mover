using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MaruMover;

internal sealed class UtilityToolsForm : Form
{
    private readonly string settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaruMover");
    private readonly CheckBox keepAwake = new() { Text = "有効にする（このウィンドウを閉じると解除）", AutoSize = true };
    private readonly CheckBox alwaysOnTop = new() { Text = "このウィンドウを最前面に固定", AutoSize = true };
    private readonly Label sleepState = new() { AutoSize = true, Text = "スリープ抑止：無効" };
    private readonly FlowLayoutPanel volumePanel = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
    private readonly TextBox ocrText = new() { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both };
    private readonly TextBox registryKey = new() { Text = @"HKEY_CURRENT_USER\Software\MaruMover", Width = 380 };
    private readonly TextBox registryName = new() { Text = "Example", Width = 180 };
    private readonly TextBox registryValue = new() { Text = "1", Width = 240 };
    private readonly ComboBox registryType = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly TextBox downloadFolder = new() { Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads", Width = 360 };
    private readonly TextBox imageSource = new() { Text = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Width = 300 };
    private readonly TextBox imageOutput = new() { Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Resized"), Width = 300 };
    private readonly NumericUpDown imageWidth = new() { Minimum = 1, Maximum = 20000, Value = 1280, Width = 90 };
    private readonly NumericUpDown imageHeight = new() { Minimum = 1, Maximum = 20000, Value = 720, Width = 90 };
    private readonly ComboBox imageFormat = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox keepRatio = new() { Text = "縦横比を維持", Checked = true, AutoSize = true };
    private readonly Label selectedColor = new() { Text = "#FFFFFF  RGB(255, 255, 255)", AutoSize = true, Padding = new Padding(8) };
    private readonly ColorDialog colorDialog = new();
    private bool sleepEnabled;

    public UtilityToolsForm()
    {
        Text = "便利ツール";
        Width = 850; Height = 690; MinimumSize = new Size(700, 550);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9F);
        BuildUi();
        FormClosing += (_, _) => SetSleepInhibition(false);
        keepAwake.CheckedChanged += (_, _) => SetSleepInhibition(keepAwake.Checked);
        alwaysOnTop.CheckedChanged += (_, _) => TopMost = alwaysOnTop.Checked;
        LoadSavedIcon();
    }

    private void BuildUi()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildIconTab());
        tabs.TabPages.Add(BuildRegistryTab());
        tabs.TabPages.Add(BuildDownloadsTab());
        tabs.TabPages.Add(BuildImageTab());
        tabs.TabPages.Add(BuildColorTab());
        tabs.TabPages.Add(BuildSleepTab());
        tabs.TabPages.Add(BuildOcrTab());
        tabs.TabPages.Add(BuildTopTab());
        tabs.TabPages.Add(BuildVolumeTab());
        tabs.TabPages.Add(BuildNetworkTab());
        Controls.Add(tabs);
    }

    private TabPage Page(string title) => new(title) { Padding = new Padding(14) };
    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
    private static Button Btn(string text, Action action)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(9, 5, 9, 5) };
        b.Click += (_, _) => action();
        return b;
    }
    private static void AddRow(Control parent, string label, Control input)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Padding = new Padding(4) };
        row.Controls.Add(new Label { Text = label, AutoSize = true, Width = 120, Padding = new Padding(0, 7, 0, 0) });
        row.Controls.Add(input);
        parent.Controls.Add(row);
    }
    private static string PickFolder(string initial)
    {
        using var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(initial) ? initial : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        return d.ShowDialog() == DialogResult.OK ? d.SelectedPath : initial;
    }

    private TabPage BuildIconTab()
    {
        var p = Page("アイコン");
        var flow = Flow();
        flow.Controls.Add(new Label { Text = "ウィンドウとタスクバーに表示する .ico ファイルを選択します。", AutoSize = true, Padding = new Padding(4) });
        flow.Controls.Add(Btn("アイコンを選択", ChooseIcon));
        flow.Controls.Add(Btn("既定に戻す", () => { Icon = SystemIcons.Application; SaveIconPath(""); }));
        p.Controls.Add(flow);
        return p;
    }

    private void ChooseIcon()
    {
        using var d = new OpenFileDialog { Filter = "アイコンファイル (*.ico)|*.ico", Title = "アプリアイコンを選択" };
        if (d.ShowDialog() != DialogResult.OK) return;
        try
        {
            using var icon = new Icon(d.FileName);
            Icon = (Icon)icon.Clone();
            SaveIconPath(d.FileName);
            MessageBox.Show("このツールウィンドウとタスクバーのアイコンを変更しました。\nEXEファイル自体のアイコンはビルド時の設定が必要です。", "アイコン");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "アイコンを読み込めません"); }
    }
    private void SaveIconPath(string path)
    {
        Directory.CreateDirectory(settingsDir);
        File.WriteAllText(Path.Combine(settingsDir, "utility-icon.txt"), path);
    }
    private void LoadSavedIcon()
    {
        try
        {
            string path = File.ReadAllText(Path.Combine(settingsDir, "utility-icon.txt"));
            if (File.Exists(path)) using (var icon = new Icon(path)) Icon = (Icon)icon.Clone();
        }
        catch { }
    }

    private TabPage BuildRegistryTab()
    {
        var p = Page("レジストリ .reg 作成");
        var flow = Flow();
        registryType.Items.AddRange(new object[] { "文字列 (REG_SZ)", "DWORD (REG_DWORD)", "展開可能文字列 (REG_EXPAND_SZ)" });
        registryType.SelectedIndex = 0;
        flow.Controls.Add(new Label { Text = "レジストリキー（HKCU / HKLM など）", AutoSize = true });
        flow.Controls.Add(registryKey);
        flow.Controls.Add(new Label { Text = "値の名前", AutoSize = true }); flow.Controls.Add(registryName);
        flow.Controls.Add(new Label { Text = "種類", AutoSize = true }); flow.Controls.Add(registryType);
        flow.Controls.Add(new Label { Text = "データ", AutoSize = true }); flow.Controls.Add(registryValue);
        flow.Controls.Add(Btn(".regファイルを作成", CreateRegistryFile));
        flow.Controls.Add(new Label { Text = "※ この機能は .reg ファイルを作成するだけです。レジストリへの登録は実行しません。", AutoSize = true, ForeColor = Color.DarkRed });
        p.Controls.Add(flow);
        return p;
    }
    private void CreateRegistryFile()
    {
        string key = registryKey.Text.Trim();
        string[] roots = { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE", "HKEY_CLASSES_ROOT", "HKEY_USERS", "HKEY_CURRENT_CONFIG" };
        if (!roots.Any(x => key.Equals(x, StringComparison.OrdinalIgnoreCase) || key.StartsWith(x + @"\", StringComparison.OrdinalIgnoreCase)))
        { MessageBox.Show("有効なレジストリルートを指定してください。"); return; }
        string data = registryValue.Text;
        string type = registryType.SelectedIndex switch { 1 => "dword:" + uint.Parse(data).ToString("x8"), 2 => "\"" + data.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"", _ => "\"" + data.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" };
        string valueName = registryName.Text.Length == 0 ? "@" : "\"" + registryName.Text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        string body = "Windows Registry Editor Version 5.00\r\n\r\n[" + key + "]\r\n" + valueName + "=" + type + "\r\n";
        using var d = new SaveFileDialog { Filter = "レジストリファイル (*.reg)|*.reg", FileName = "MaruMover-Registry.reg" };
        if (d.ShowDialog() == DialogResult.OK) File.WriteAllText(d.FileName, body, new UTF8Encoding(true));
    }

    private TabPage BuildDownloadsTab()
    {
        var p = Page("ダウンロード自動仕分け");
        var flow = Flow();
        flow.Controls.Add(new Label { Text = "拡張子ごとにフォルダーへ移動します。実行前に一覧を確認できます。", AutoSize = true });
        flow.Controls.Add(downloadFolder);
        flow.Controls.Add(Btn("参照", () => downloadFolder.Text = PickFolder(downloadFolder.Text)));
        flow.Controls.Add(Btn("仕分けプレビュー", () => SortDownloads(true)));
        flow.Controls.Add(Btn("仕分け実行", () => SortDownloads(false)));
        p.Controls.Add(flow);
        return p;
    }
    private void SortDownloads(bool preview)
    {
        string root = downloadFolder.Text;
        if (!Directory.Exists(root)) { MessageBox.Show("フォルダーが存在しません。"); return; }
        var files = Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly).ToArray();
        var groups = files.GroupBy(f => CategoryFor(Path.GetExtension(f))).Where(g => g.Key.Length > 0).ToArray();
        string report = string.Join(Environment.NewLine, groups.Select(g => $"{g.Key}: {g.Count()} 件"));
        if (preview) { MessageBox.Show(report.Length == 0 ? "仕分け対象はありません。" : report, "仕分けプレビュー"); return; }
        if (groups.Sum(g => g.Count()) == 0) { MessageBox.Show("仕分け対象はありません。"); return; }
        if (MessageBox.Show(report + "\n\nこの内容で移動しますか？", "確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        int moved = 0, skipped = 0;
        foreach (var group in groups)
        {
            string dir = Path.Combine(root, group.Key);
            Directory.CreateDirectory(dir);
            foreach (string file in group)
            {
                string target = Path.Combine(dir, Path.GetFileName(file));
                if (File.Exists(target)) { skipped++; continue; }
                try { File.Move(file, target); moved++; } catch { skipped++; }
            }
        }
        MessageBox.Show($"移動: {moved} 件\nスキップ: {skipped} 件", "仕分け完了");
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

    private TabPage BuildImageTab()
    {
        var p = Page("画像一括リサイズ・変換");
        var flow = Flow();
        imageFormat.Items.AddRange(new object[] { "元の形式", "PNG", "JPEG", "BMP" }); imageFormat.SelectedIndex = 0;
        flow.Controls.Add(new Label { Text = "入力フォルダー", AutoSize = true }); flow.Controls.Add(imageSource); flow.Controls.Add(Btn("参照", () => imageSource.Text = PickFolder(imageSource.Text)));
        flow.Controls.Add(new Label { Text = "出力フォルダー", AutoSize = true }); flow.Controls.Add(imageOutput); flow.Controls.Add(Btn("参照", () => imageOutput.Text = PickFolder(imageOutput.Text)));
        flow.Controls.Add(new Label { Text = "幅", AutoSize = true }); flow.Controls.Add(imageWidth);
        flow.Controls.Add(new Label { Text = "高さ", AutoSize = true }); flow.Controls.Add(imageHeight);
        flow.Controls.Add(keepRatio); flow.Controls.Add(new Label { Text = "出力形式", AutoSize = true }); flow.Controls.Add(imageFormat);
        flow.Controls.Add(Btn("一括処理", ResizeImages));
        p.Controls.Add(flow);
        return p;
    }
    private void ResizeImages()
    {
        if (!Directory.Exists(imageSource.Text)) { MessageBox.Show("入力フォルダーがありません。"); return; }
        string[] files = Directory.EnumerateFiles(imageSource.Text).Where(f => new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToArray();
        if (files.Length == 0) { MessageBox.Show("対応画像がありません。"); return; }
        if (Path.GetFullPath(imageSource.Text).TrimEnd('\\') == Path.GetFullPath(imageOutput.Text).TrimEnd('\\')) { MessageBox.Show("入力と出力は別フォルダーにしてください。"); return; }
        if (MessageBox.Show($"{files.Length} 枚の画像を処理します。続行しますか？", "確認", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        Directory.CreateDirectory(imageOutput.Text);
        int ok = 0, fail = 0;
        foreach (string file in files)
        {
            try
            {
                using var original = Image.FromFile(file);
                int w = (int)imageWidth.Value, h = (int)imageHeight.Value;
                if (keepRatio.Checked) { double scale = Math.Min((double)w / original.Width, (double)h / original.Height); w = Math.Max(1, (int)(original.Width * scale)); h = Math.Max(1, (int)(original.Height * scale)); }
                using var bitmap = new Bitmap(w, h);
                using (var g = Graphics.FromImage(bitmap)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality; g.DrawImage(original, 0, 0, w, h); }
                string ext = imageFormat.SelectedIndex switch { 1 => ".png", 2 => ".jpg", 3 => ".bmp", _ => Path.GetExtension(file) };
                ImageFormat fmt = ext.ToLowerInvariant() switch { ".png" => ImageFormat.Png, ".jpg" or ".jpeg" => ImageFormat.Jpeg, ".bmp" => ImageFormat.Bmp, ".gif" => ImageFormat.Gif, ".tif" or ".tiff" => ImageFormat.Tiff, _ => ImageFormat.Png };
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
        var p = Page("カラーピッカー");
        var flow = Flow();
        flow.Controls.Add(selectedColor);
        flow.Controls.Add(Btn("色を選択", () => { if (colorDialog.ShowDialog() == DialogResult.OK) { var c = colorDialog.Color; selectedColor.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}  RGB({c.R}, {c.G}, {c.B})"; selectedColor.BackColor = c; selectedColor.ForeColor = c.GetBrightness() < .5 ? Color.White : Color.Black; } }));
        flow.Controls.Add(Btn("HEXをコピー", () => Clipboard.SetText(selectedColor.Text.Split(' ')[0])));
        p.Controls.Add(flow);
        return p;
    }

    private TabPage BuildSleepTab()
    {
        var p = Page("一時スリープ抑止");
        var flow = Flow(); flow.Controls.Add(keepAwake); flow.Controls.Add(sleepState);
        flow.Controls.Add(new Label { Text = "Windowsの電源管理に一時的な実行要求を送ります。設定変更やレジストリ変更は行いません。", AutoSize = true });
        p.Controls.Add(flow); return p;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint flags);
    private void SetSleepInhibition(bool enabled)
    {
        sleepEnabled = enabled;
        uint result = SetThreadExecutionState(enabled ? 0x80000002 : 0x80000000);
        sleepState.Text = result == 0 ? "スリープ抑止：設定に失敗" : enabled ? "スリープ抑止：有効" : "スリープ抑止：無効";
    }

    private TabPage BuildOcrTab()
    {
        var p = Page("画面テキスト抽出");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var flow = Flow(); flow.Controls.Add(Btn("画面上のテキストを抽出", () => ExtractScreenText()));
        flow.Controls.Add(Btn("抽出結果をコピー", () => { if (ocrText.Text.Length > 0) Clipboard.SetText(ocrText.Text); }));
        layout.Controls.Add(flow, 0, 0); layout.Controls.Add(ocrText, 0, 1); p.Controls.Add(layout); return p;
    }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private void ExtractScreenText()
    {
        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || !GetWindowRect(window, out var rect)) return true;
            var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds.IntersectsWith(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)));
            if (screen is null) return true;
            AddWindowText(window, lines, seen);
            EnumChildWindows(window, (child, _) => { AddWindowText(child, lines, seen); return true; }, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        ocrText.Text = lines.Count == 0
            ? "取得できるウィンドウテキストがありませんでした。画像内の文字や独自描画UIは対象外です。"
            : string.Join(Environment.NewLine, lines);
    }

    private static void AddWindowText(IntPtr handle, List<string> lines, HashSet<string> seen)
    {
        int length = Math.Clamp(GetWindowTextLength(handle), 0, 4096);
        if (length == 0) return;
        var buffer = new StringBuilder(length + 1);
        GetWindowText(handle, buffer, buffer.Capacity);
        string value = buffer.ToString().Trim();
        if (value.Length > 0 && seen.Add(value)) lines.Add(value);
    }

    private TabPage BuildTopTab()
    {
        var p = Page("最前面固定");
        var flow = Flow(); flow.Controls.Add(alwaysOnTop);
        flow.Controls.Add(new Label { Text = "有効にすると、このツールウィンドウを他のウィンドウより前面に表示します。", AutoSize = true });
        p.Controls.Add(flow); return p;
    }

    private TabPage BuildVolumeTab()
    {
        var p = Page("アプリ別音量");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var flow = Flow(); flow.Controls.Add(Btn("音量セッションを更新", RefreshVolumeSessions));
        layout.Controls.Add(flow, 0, 0); layout.Controls.Add(volumePanel, 0, 1); p.Controls.Add(layout);
        return p;
    }
    private void RefreshVolumeSessions()
    {
        volumePanel.Controls.Clear();
        try
        {
            foreach (var session in AudioSessions.GetSessions())
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Width = 760, Padding = new Padding(3) };
                row.Controls.Add(new Label { Text = session.Name, Width = 230, AutoEllipsis = true, Padding = new Padding(0, 7, 0, 0) });
                var slider = new TrackBar { Minimum = 0, Maximum = 100, Value = session.Volume, TickFrequency = 10, Width = 300 };
                slider.Scroll += (_, _) => session.SetVolume(slider.Value);
                var mute = new CheckBox { Text = "ミュート", Checked = session.Muted, AutoSize = true };
                mute.CheckedChanged += (_, _) => session.SetMute(mute.Checked);
                row.Controls.Add(slider); row.Controls.Add(mute); volumePanel.Controls.Add(row);
            }
            if (volumePanel.Controls.Count == 0) volumePanel.Controls.Add(new Label { Text = "音声を再生しているアプリが見つかりません。" });
        }
        catch (Exception ex) { MessageBox.Show("音量セッションを取得できませんでした。\n" + ex.Message, "アプリ別音量"); }
    }

    private TabPage BuildNetworkTab()
    {
        var p = Page("ネットワーク診断");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var output = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both };
        var flow = Flow(); flow.Controls.Add(Btn("ワンクリック診断", async () => output.Text = await RunNetworkDiagnosticsAsync()));
        flow.Controls.Add(Btn("結果をコピー", () => { if (output.Text.Length > 0) Clipboard.SetText(output.Text); }));
        layout.Controls.Add(flow, 0, 0); layout.Controls.Add(output, 0, 1); p.Controls.Add(layout); return p;
    }
    private static async Task<string> RunNetworkDiagnosticsAsync()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== ネットワーク診断 ===").AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        try { sb.AppendLine("DNS: " + string.Join(", ", (await System.Net.Dns.GetHostAddressesAsync("github.com")).Select(address => address.ToString()))); }
        catch (Exception ex) { sb.AppendLine("DNS失敗: " + ex.Message); }
        try
        {
            using var ping = new System.Net.NetworkInformation.Ping();
            var reply = await ping.SendPingAsync("1.1.1.1", 3000);
            sb.AppendLine($"外部疎通: {reply.Status} ({reply.RoundtripTime} ms)");
        }
        catch (Exception ex) { sb.AppendLine("Ping失敗: " + ex.Message); }
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync("https://www.microsoft.com", HttpCompletionOption.ResponseHeadersRead);
            sb.AppendLine($"HTTPS: {(int)response.StatusCode} {response.ReasonPhrase}");
        }
        catch (Exception ex) { sb.AppendLine("HTTPS失敗: " + ex.Message); }
        try
        {
            var psi = new ProcessStartInfo("ipconfig", "/all") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var process = Process.Start(psi)!;
            string text = await process.StandardOutput.ReadToEndAsync(); await process.WaitForExitAsync();
            sb.AppendLine().AppendLine("=== IP設定 ===").AppendLine(text);
        }
        catch (Exception ex) { sb.AppendLine("IP情報取得失敗: " + ex.Message); }
        return sb.ToString();
    }
}

internal sealed class AudioSession
{
    private readonly ISimpleAudioVolume volume;
    public string Name { get; }
    public int Volume => (int)Math.Round(GetVolume() * 100);
    public bool Muted => GetMute();
    internal AudioSession(string name, ISimpleAudioVolume volume) { Name = name; this.volume = volume; }
    private float GetVolume() { volume.GetMasterVolume(out float v); return v; }
    private bool GetMute() { volume.GetMute(out bool v); return v; }
    public void SetVolume(int value) => volume.SetMasterVolume(Math.Clamp(value, 0, 100) / 100f, Guid.Empty);
    public void SetMute(bool value) => volume.SetMute(value, Guid.Empty);
}

internal static class AudioSessions
{
    public static List<AudioSession> GetSessions()
    {
        var result = new List<AudioSession>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint(0, 0, out IMMDevice device);
        Guid iid = typeof(IAudioSessionManager2).GUID;
        device.Activate(ref iid, 23, IntPtr.Zero, out object managerObject);
        var manager = (IAudioSessionManager2)managerObject;
        manager.GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        sessions.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            sessions.GetSession(i, out IAudioSessionControl control);
            var control2 = (IAudioSessionControl2)control;
            control2.GetProcessId(out uint pid);
            string name;
            try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name = "システム音声"; }
            Guid simpleIid = typeof(ISimpleAudioVolume).GUID;
            Marshal.QueryInterface(Marshal.GetIUnknownForObject(control), ref simpleIid, out IntPtr ptr);
            try
            {
                var simple = (ISimpleAudioVolume)Marshal.GetObjectForIUnknown(ptr);
                result.Add(new AudioSession(name, simple));
            }
            finally { Marshal.Release(ptr); }
        }
        return result;
    }
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumerator { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
}
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr control);
    int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr volume);
    int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
}
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    int GetCount(out int count);
    int GetSession(int index, out IAudioSessionControl session);
}
[ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl
{
    int GetState(out int state);
    int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
    int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
    int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
    int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
    int GetGroupingParam(out Guid grouping);
    int SetGroupingParam(ref Guid grouping, ref Guid context);
    int RegisterAudioSessionNotification(IntPtr notification);
    int UnregisterAudioSessionNotification(IntPtr notification);
}
[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2 : IAudioSessionControl
{
    int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    int GetProcessId(out uint processId);
    int IsSystemSoundsSession();
    int SetDuckingPreference(bool optOut);
}
[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    int SetMasterVolume(float level, Guid eventContext);
    int GetMasterVolume(out float level);
    int SetMute(bool mute, Guid eventContext);
    int GetMute(out bool mute);
}

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MaruMover;

internal sealed class ExtraToolsForm : Form
{
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    public ExtraToolsForm()
    {
        Text = "まとめるくんと移すくん - 追加の便利機能10選";
        Width = 1000; Height = 760; MinimumSize = new Size(680, 500);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(246, 248, 251);
        tabs.TabPages.Add(HashTab());
        tabs.TabPages.Add(RenameTab());
        tabs.TabPages.Add(DuplicateTab());
        tabs.TabPages.Add(FolderSizeTab());
        tabs.TabPages.Add(EmptyFolderTab());
        tabs.TabPages.Add(TimestampTab());
        tabs.TabPages.Add(TextCaseTab());
        tabs.TabPages.Add(Base64Tab());
        tabs.TabPages.Add(UrlTab());
        tabs.TabPages.Add(DiffTab());
        Controls.Add(tabs);
    }

    private static TabPage Page(string title) => new(title) { Padding = new Padding(12), AutoScroll = true, BackColor = Color.FromArgb(249, 250, 252) };
    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
    public void AppendTabsTo(TabControl target)
    {
        while (tabs.TabPages.Count > 0)
        {
            var page = tabs.TabPages[0];
            tabs.TabPages.RemoveAt(0);
            target.TabPages.Add(page);
        }
    }

    private static Button Btn(string text, Action action) { var b = new Button { Text = text, AutoSize = true, Padding = new Padding(8, 4, 8, 4) }; b.Click += (_, _) => action(); return b; }
    private static string Folder(string initial) { using var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(initial) ? initial : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }; return d.ShowDialog() == DialogResult.OK ? d.SelectedPath : initial; }
    private static TextBox Output() => new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false };
    private static void CopyText(TextBox box) { if (box.Text.Length > 0) Clipboard.SetText(box.Text); }

    // 1. SHA-256/SHA-512 file hash
    private TabPage HashTab()
    {
        var p = Page("ファイルハッシュ");
        var path = new TextBox { Width = 520 };
        var result = Output();
        var f = Flow(); f.Controls.Add(path);
        f.Controls.Add(Btn("ファイル選択", () => { using var d = new OpenFileDialog(); if (d.ShowDialog() == DialogResult.OK) path.Text = d.FileName; }));
        f.Controls.Add(Btn("SHA-256 / SHA-512 計算", () =>
        {
            try { using var s = File.OpenRead(path.Text); result.Text = "SHA-256: " + Convert.ToHexString(SHA256.HashData(s)) + Environment.NewLine; s.Position = 0; result.AppendText("SHA-512: " + Convert.ToHexString(SHA512.HashData(s))); }
            catch (Exception ex) { result.Text = ex.Message; }
        }));
        f.Controls.Add(Btn("コピー", () => CopyText(result)));
        p.Controls.Add(result); p.Controls.Add(f); return p;
    }

    // 2. Batch rename with preview
    private TabPage RenameTab()
    {
        var p = Page("一括リネーム");
        var folder = new TextBox { Width = 430, Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        var prefix = new TextBox { Width = 180, Text = "File" };
        var output = Output();
        var f = Flow(); f.Controls.Add(folder); f.Controls.Add(Btn("フォルダー", () => folder.Text = Folder(folder.Text)));
        f.Controls.Add(new Label { Text = "新しい名前の先頭文字:", AutoSize = true }); f.Controls.Add(prefix);
        f.Controls.Add(Btn("プレビュー", () => output.Text = RenamePreview(folder.Text, prefix.Text)));
        f.Controls.Add(Btn("リネーム実行", () => ApplyRename(folder.Text, prefix.Text, output)));
        p.Controls.Add(output); p.Controls.Add(f); return p;
    }
    private static string RenamePreview(string dir, string prefix)
    {
        if (!Directory.Exists(dir)) return "フォルダーがありません。";
        return string.Join(Environment.NewLine, Directory.EnumerateFiles(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select((x, i) => Path.GetFileName(x) + "  →  " + prefix + (i + 1).ToString("D3") + Path.GetExtension(x)));
    }
    private static void ApplyRename(string dir, string prefix, TextBox output)
    {
        if (!Directory.Exists(dir)) { output.Text = "フォルダーがありません。"; return; }
        var files = Directory.EnumerateFiles(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        if (MessageBox.Show(files.Length + " 件のファイル名を変更します。よろしいですか？", "一括リネーム", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        string temp = Path.Combine(Path.GetTempPath(), "MaruMoverRename-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var staged = new List<(string Temp, string Dest)>();
            for (int i = 0; i < files.Length; i++) { string t = Path.Combine(temp, i.ToString()); File.Move(files[i], t); staged.Add((t, Path.Combine(dir, prefix + (i + 1).ToString("D3") + Path.GetExtension(files[i])))); }
            foreach (var x in staged) { if (File.Exists(x.Dest)) throw new IOException("同名ファイルが存在します: " + x.Dest); File.Move(x.Temp, x.Dest); }
            output.Text = "変更完了: " + files.Length + " 件";
        }
        catch (Exception ex) { output.Text = "エラー: " + ex.Message + Environment.NewLine + "一時フォルダー: " + temp; }
        finally { try { if (Directory.Exists(temp) && !Directory.EnumerateFileSystemEntries(temp).Any()) Directory.Delete(temp); } catch { } }
    }

    // 3. Find duplicate files by content hash
    private TabPage DuplicateTab()
    {
        var p = Page("重複ファイル検出");
        var folder = new TextBox { Width = 500, Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        var output = Output(); var f = Flow(); f.Controls.Add(folder);
        f.Controls.Add(Btn("参照", () => folder.Text = Folder(folder.Text)));
        f.Controls.Add(Btn("重複を検索", () =>
        {
            if (!Directory.Exists(folder.Text)) { output.Text = "フォルダーがありません。"; return; }
            var groups = Directory.EnumerateFiles(folder.Text, "*", SearchOption.AllDirectories).Select(file => new { File = file, Hash = HashFile(file) }).Where(x => x.Hash != null).GroupBy(x => x.Hash!).Where(g => g.Count() > 1);
            output.Text = string.Join(Environment.NewLine + Environment.NewLine, groups.Select(g => "同一内容:" + Environment.NewLine + string.Join(Environment.NewLine, g.Select(x => x.File))));
        }));
        p.Controls.Add(output); p.Controls.Add(f); return p;
    }
    private static string? HashFile(string path) { try { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)); } catch { return null; } }

    // 4. Folder size calculator
    private TabPage FolderSizeTab()
    {
        var p = Page("フォルダー容量");
        var folder = new TextBox { Width = 500, Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        var output = Output(); var f = Flow(); f.Controls.Add(folder); f.Controls.Add(Btn("参照", () => folder.Text = Folder(folder.Text)));
        f.Controls.Add(Btn("容量を計算", () =>
        {
            try { long bytes = Directory.EnumerateFiles(folder.Text, "*", SearchOption.AllDirectories).Sum(x => { try { return new FileInfo(x).Length; } catch { return 0L; } }); output.Text = $"合計: {bytes:N0} bytes\r\n{bytes / 1024d / 1024d / 1024d:0.###} GiB"; }
            catch (Exception ex) { output.Text = ex.Message; }
        }));
        p.Controls.Add(output); p.Controls.Add(f); return p;
    }

    // 5. Empty folder finder/remover
    private TabPage EmptyFolderTab()
    {
        var p = Page("空フォルダー整理");
        var folder = new TextBox { Width = 500, Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        var output = Output(); var f = Flow(); f.Controls.Add(folder); f.Controls.Add(Btn("参照", () => folder.Text = Folder(folder.Text)));
        f.Controls.Add(Btn("空フォルダーを検索", () => output.Text = string.Join(Environment.NewLine, FindEmpty(folder.Text))));
        f.Controls.Add(Btn("表示された空フォルダーを削除", () =>
        {
            var dirs = output.Lines.Where(Directory.Exists).OrderByDescending(x => x.Length).ToArray();
            if (dirs.Length == 0) return;
            if (MessageBox.Show(dirs.Length + " 個の空フォルダーを削除しますか？", "確認", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            int n = 0; foreach (var d in dirs) try { if (!Directory.EnumerateFileSystemEntries(d).Any()) { Directory.Delete(d); n++; } } catch { }
            output.Text = "削除: " + n + " 個";
        }));
        p.Controls.Add(output); p.Controls.Add(f); return p;
    }
    private static IEnumerable<string> FindEmpty(string root)
    {
        if (!Directory.Exists(root)) yield break;
        var dirs = Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToArray();
        foreach (var d in dirs) { bool empty = false; try { empty = !Directory.EnumerateFileSystemEntries(d).Any(); } catch { } if (empty) yield return d; }
    }

    // 6. Timestamp viewer/editor
    private TabPage TimestampTab()
    {
        var p = Page("日時情報の確認・変更");
        var path = new TextBox { Width = 500 }; var output = Output(); var f = Flow(); f.Controls.Add(path);
        f.Controls.Add(Btn("ファイル選択", () => { using var d = new OpenFileDialog(); if (d.ShowDialog() == DialogResult.OK) path.Text = d.FileName; }));
        f.Controls.Add(Btn("日時を表示", () => { try { var x = new FileInfo(path.Text); output.Text = $"作成: {x.CreationTime:yyyy-MM-dd HH:mm:ss}\r\n更新: {x.LastWriteTime:yyyy-MM-dd HH:mm:ss}\r\nアクセス: {x.LastAccessTime:yyyy-MM-dd HH:mm:ss}"; } catch (Exception ex) { output.Text = ex.Message; } }));
        f.Controls.Add(Btn("更新日時を現在時刻に設定", () => { try { File.SetLastWriteTime(path.Text, DateTime.Now); output.Text = "更新日時を変更しました。"; } catch (Exception ex) { output.Text = ex.Message; } }));
        p.Controls.Add(output); p.Controls.Add(f); return p;
    }

    // 7. Text case and whitespace conversion
    private TabPage TextCaseTab()
    {
        var p = Page("テキスト整形");
        var input = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both };
        var output = Output(); var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 230 };
        split.Panel1.Controls.Add(input); split.Panel2.Controls.Add(output);
        var f = Flow();
        f.Controls.Add(Btn("大文字", () => output.Text = input.Text.ToUpperInvariant()));
        f.Controls.Add(Btn("小文字", () => output.Text = input.Text.ToLowerInvariant()));
        f.Controls.Add(Btn("前後空白除去", () => output.Text = string.Join(Environment.NewLine, input.Lines.Select(x => x.Trim()))));
        f.Controls.Add(Btn("空行削除", () => output.Text = string.Join(Environment.NewLine, input.Lines.Where(x => !string.IsNullOrWhiteSpace(x)))));
        f.Controls.Add(Btn("重複行削除", () => output.Text = string.Join(Environment.NewLine, input.Lines.Distinct(StringComparer.Ordinal))));
        f.Controls.Add(Btn("コピー", () => CopyText(output)));
        p.Controls.Add(split); p.Controls.Add(f); f.BringToFront(); return p;
    }

    // 8. Base64 encode/decode
    private TabPage Base64Tab()
    {
        var p = Page("Base64変換"); var input = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both }; var output = Output();
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 230 }; split.Panel1.Controls.Add(input); split.Panel2.Controls.Add(output);
        var f = Flow(); f.Controls.Add(Btn("Base64エンコード", () => output.Text = Convert.ToBase64String(Encoding.UTF8.GetBytes(input.Text))));
        f.Controls.Add(Btn("Base64デコード", () => { try { output.Text = Encoding.UTF8.GetString(Convert.FromBase64String(input.Text.Trim())); } catch (Exception ex) { output.Text = "変換エラー: " + ex.Message; } }));
        f.Controls.Add(Btn("コピー", () => CopyText(output))); p.Controls.Add(split); p.Controls.Add(f); f.BringToFront(); return p;
    }

    // 9. URL encode/decode
    private TabPage UrlTab()
    {
        var p = Page("URLエンコード"); var input = new TextBox { Dock = DockStyle.Fill, Multiline = true }; var output = Output();
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 230 }; split.Panel1.Controls.Add(input); split.Panel2.Controls.Add(output);
        var f = Flow(); f.Controls.Add(Btn("URLエンコード", () => output.Text = Uri.EscapeDataString(input.Text)));
        f.Controls.Add(Btn("URLデコード", () => { try { output.Text = Uri.UnescapeDataString(input.Text); } catch (Exception ex) { output.Text = ex.Message; } }));
        f.Controls.Add(Btn("コピー", () => CopyText(output))); p.Controls.Add(split); p.Controls.Add(f); f.BringToFront(); return p;
    }

    // 10. Line-by-line text comparison
    private TabPage DiffTab()
    {
        var p = Page("テキスト比較");
        var left = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both };
        var right = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both };
        var output = Output();
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 420 }; split.Panel1.Controls.Add(left); split.Panel2.Controls.Add(right);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 }; layout.RowStyles.Add(new RowStyle(SizeType.Percent, 65)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 35)); layout.Controls.Add(split,0,0); layout.Controls.Add(output,0,1);
        var f = Flow(); f.Controls.Add(Btn("行単位で比較", () =>
        {
            var a = left.Lines; var b = right.Lines; int count = Math.Max(a.Length,b.Length); var sb = new StringBuilder();
            for (int i=0;i<count;i++) { string x=i<a.Length?a[i]:""; string y=i<b.Length?b[i]:""; if (x!=y) sb.AppendLine($"行 {i+1}: - {x}").AppendLine($"       + {y}"); }
            output.Text = sb.Length==0 ? "差分はありません。" : sb.ToString();
        }));
        p.Controls.Add(layout); p.Controls.Add(f); f.BringToFront(); return p;
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MaruMover;

internal sealed record OperationChange(
    string SourcePath, string TargetPath, byte[] SourceBytes,
    bool TargetExisted, byte[]? TargetBeforeBytes, bool SourceRemoved,
    string? TargetAfterHash = null);

internal sealed record OperationResult(
    int Moved, int Copied, int Merged, int Skipped, int Failed,
    List<OperationChange> Changes);

internal sealed class FileMergeService
{
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".txt",".md",".markdown",".csv",".tsv",".log",".json",".xml",".html",".htm",".css",".js",".py",".cs",".c",".h",".cpp",".hpp",".java",".php",".rs",".go",".sql",".yaml",".yml",".ini",".cfg",".toml",".ps1",".bat",".cmd",".sh" };

    private static (string Name, int Index) Normalize(string path)
    {
        string stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
        Match m = Regex.Match(stem, @"^(?<base>.*?)(?:\s+\((?<n>\d+)\))?$");
        int n = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : 0;
        return (m.Groups["base"].Value + ext, n);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string ReadText(byte[] bytes, out Encoding encoding)
    {
        if (bytes.Contains((byte)0)) throw new InvalidDataException("バイナリファイルは結合できません。");
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        { encoding = new UTF8Encoding(true); return encoding.GetString(bytes, 3, bytes.Length - 3); }
        try { encoding = new UTF8Encoding(false, true); return encoding.GetString(bytes); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            encoding = Encoding.GetEncoding(932);
            return encoding.GetString(bytes);
        }
    }

    public async Task<OperationResult> RunAsync(
        string source, string destination, string[] extensions, bool recursive, bool copy,
        bool contentHeading, IProgress<(int current,int total,string name)> progress, CancellationToken token)
    {
        source = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        bool combine = string.Equals(Path.TrimEndingDirectorySeparator(source), Path.TrimEndingDirectorySeparator(destination), StringComparison.OrdinalIgnoreCase);
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("移動元フォルダーがありません。");

        var option = (recursive || combine) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var files = Directory.EnumerateFiles(source, "*", option)
            .Where(p => extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
            .Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0)
            .Where(p => !combine || !string.Equals(Path.GetDirectoryName(p), source, StringComparison.OrdinalIgnoreCase) || Normalize(p).Index > 0)
            .OrderBy(p => Normalize(p).Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => Normalize(p).Index)
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();

        // 同一フォルダー内での再走査や、処理中に生成した出力の再取り込みを防ぐため、
        // 実行開始時点のファイル一覧を固定してから処理する。
        Directory.CreateDirectory(destination);
        int moved=0,copiedCount=0,merged=0,skipped=0,failed=0,index=0;
        var changes = new List<OperationChange>();

        foreach (string file in files)
        {
            token.ThrowIfCancellationRequested(); index++;
            progress.Report((index,files.Count,Path.GetFileName(file)));
            try
            {
                if (!File.Exists(file)) { skipped++; continue; }
                byte[] input = await File.ReadAllBytesAsync(file,token);
                string ext = Path.GetExtension(file);
                bool text = TextExtensions.Contains(ext);
                string targetName = combine && text ? Normalize(file).Name : Path.GetFileName(file);
                string target = Path.GetFullPath(Path.Combine(destination,targetName));
                if (string.Equals(Path.GetFullPath(file),target,StringComparison.OrdinalIgnoreCase))
                { skipped++; continue; }
                if (Directory.Exists(target)) { skipped++; continue; }

                if (File.Exists(target) && text)
                {
                    byte[] old = await File.ReadAllBytesAsync(target,token);
                    string added = ReadText(input,out _);
                    string existing = ReadText(old,out Encoding enc);
                    string heading;
                    if (contentHeading)
                    {
                        string first = added.Split(new[]{"\r\n","\n","\r"},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).FirstOrDefault(x=>x.Length>0) ?? "空のファイル";
                        if (first.Length>72) first=first[..72]+"…";
                        heading = $"// 内容の概要: {first}（元ファイル: {Path.GetFileName(file)}）";
                    }
                    else heading = $"// ここから <{Path.GetDirectoryName(file)}>";
                    string gap = existing.Length==0 || existing.EndsWith("\n") ? "" : Environment.NewLine;
                    string result = existing + gap + Environment.NewLine + heading + Environment.NewLine + Environment.NewLine + added;
                    byte[] output = enc.GetBytes(result);
                    string afterHash = Hash(output);
                    await File.WriteAllBytesAsync(target,output,token);
                    bool removed = !copy;
                    if (removed) File.Delete(file);
                    changes.Add(new OperationChange(file,target,input,true,old,removed,afterHash));
                    merged++;
                }
                else if (File.Exists(target) && combine) skipped++;
                else
                {
                    string actual=target;
                    if (File.Exists(actual))
                    {
                        int n=1;
                        do { actual=Path.Combine(destination,$"{Path.GetFileNameWithoutExtension(target)} ({n++}){ext}"); }
                        while(File.Exists(actual)||Directory.Exists(actual));
                    }
                    string afterHash = Hash(input);
                    if(copy) { File.Copy(file,actual); copiedCount++; }
                    else { File.Move(file,actual); moved++; }
                    changes.Add(new OperationChange(file,actual,input,false,null,!copy,afterHash));
                }
            }
            catch(OperationCanceledException){throw;}
            catch { failed++; }
        }
        return new OperationResult(moved,copiedCount,merged,skipped,failed,changes);
    }

    public static void Undo(IReadOnlyList<OperationChange> changes)
    {
        // 変更を始める前に、全対象の現在状態と復元先を検証する。
        // 旧形式の履歴（ハッシュなし）は安全性を確認できないためUndoを拒否する。
        var expected = new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in changes.AsEnumerable().Reverse())
        {
            string target = Path.GetFullPath(change.TargetPath);
            if (change.TargetAfterHash is null)
                throw new IOException($"古いUndo履歴のため安全性を検証できません: {target}");

            if (!expected.TryGetValue(target,out string? currentExpected))
            {
                if (!File.Exists(target))
                    throw new IOException($"Undo対象ファイルが見つかりません: {target}");
                currentExpected = Hash(File.ReadAllBytes(target));
            }
            if (currentExpected is null || !string.Equals(currentExpected,change.TargetAfterHash,StringComparison.OrdinalIgnoreCase))
                throw new IOException($"処理後にファイルが変更されています。Undoを中止しました: {target}");

            expected[target] = change.TargetExisted
                ? (change.TargetBeforeBytes is null ? throw new IOException("結合前のバックアップがありません。") : Hash(change.TargetBeforeBytes))
                : null;

            if (change.SourceRemoved && File.Exists(change.SourcePath))
                throw new IOException($"復元先に同名ファイルが存在するためUndoできません: {change.SourcePath}");
        }

        foreach (var change in changes.AsEnumerable().Reverse())
        {
            if (change.TargetExisted)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(change.TargetPath)!);
                File.WriteAllBytes(change.TargetPath,change.TargetBeforeBytes!);
            }
            else if (File.Exists(change.TargetPath))
            {
                File.Delete(change.TargetPath);
            }

            if (change.SourceRemoved)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(change.SourcePath)!);
                File.WriteAllBytes(change.SourcePath,change.SourceBytes);
            }
        }
    }
}

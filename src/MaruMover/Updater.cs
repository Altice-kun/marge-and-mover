using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Net;

namespace MaruMover;

internal sealed class Updater
{
    private const string ReleasesApi = "https://api.github.com/repos/Altice-kun/marge-and-mover/releases?per_page=30";
    private const string AssetName = "MaruMover-win-x64.zip";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    private const int MaxAttempts = 4;

    private static async Task<HttpResponseMessage> GetWithRetryAsync(string url, HttpCompletionOption completion, CancellationToken token)
    {
        for (int attempt = 1; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var response = await Client.GetAsync(url, completion, token);
                int code = (int)response.StatusCode;
                bool transient = code == 408 || code == 429 || code == 500 || code == 502 || code == 503 || code == 504;
                if (!transient || attempt >= MaxAttempts)
                {
                    if (code == 504)
                    {
                        response.Dispose();
                        throw new HttpRequestException("アップデートサーバーが応答を返すまでに時間がかかりすぎました（HTTP 504）。少し時間をおいて再試行してください。", null, HttpStatusCode.GatewayTimeout);
                    }
                    return response;
                }
                TimeSpan delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Min(2 << (attempt - 1), 16));
                response.Dispose();
                await Task.Delay(delay, token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && attempt < MaxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(2 << (attempt - 1), 16)), token);
            }
            catch (HttpRequestException) when (attempt < MaxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(2 << (attempt - 1), 16)), token);
            }
        }
    }

    private static async Task<string> DownloadAssetWithRetryAsync(Uri uri, Version version, IProgress<string>? status, CancellationToken token)
    {
        Exception? lastError = null;
        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            token.ThrowIfCancellationRequested();
            string zip = Path.Combine(Path.GetTempPath(), $"marumover-{Guid.NewGuid():N}.zip");
            try
            {
                status?.Report($"バージョン {version} をダウンロード中... ({attempt}/{MaxAttempts})");
                using var response = await GetWithRetryAsync(uri.ToString(), HttpCompletionOption.ResponseHeadersRead, token);
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"アップデートファイルの取得に失敗しました（HTTP {(int)response.StatusCode} {response.ReasonPhrase}）。", null, response.StatusCode);

                await using (var output = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await response.Content.CopyToAsync(output, token);
                    await output.FlushAsync(token);
                }

                // ZIPとして最後まで読み取れることを確認してから、更新処理へ渡す。
                using (var archive = ZipFile.OpenRead(zip))
                {
                    if (archive.Entries.Count == 0)
                        throw new InvalidDataException("ダウンロードした更新ZIPにファイルがありません。");
                }
                return zip;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                TryDelete(zip);
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is IOException || ex is InvalidDataException || ex is TaskCanceledException)
            {
                lastError = ex;
                TryDelete(zip);
                if (attempt == MaxAttempts) break;
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(2 << (attempt - 1), 16)), token);
            }
            catch
            {
                TryDelete(zip);
                throw;
            }
        }

        throw new IOException($"更新ファイルのダウンロードに失敗しました。通信が途中で切断された可能性があります。{MaxAttempts}回試行しました。", lastError);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    public string LastCheckMessage { get; private set; } = "アップデートを確認していません。";

    static Updater()
    {
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("MaruMover-Updater/2.0");
        Client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<string?> DownloadUpdateAsync(IProgress<string>? status = null, CancellationToken token = default)
    {
        LastCheckMessage = "アップデートを確認中...";
        status?.Report(LastCheckMessage);

        using var response = await GetWithRetryAsync(ReleasesApi, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            LastCheckMessage = "公開済みのアップデートはまだありません。GitHub Releasesでリリースを公開してください。";
            status?.Report(LastCheckMessage);
            return null;
        }

        if (response.StatusCode == HttpStatusCode.Forbidden && response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.FirstOrDefault() == "0")
            throw new HttpRequestException("GitHub APIの確認回数上限に達しました。時間をおいて再試行してください。");

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"アップデート情報の取得に失敗しました（HTTP {(int)response.StatusCode} {response.ReasonPhrase}）。時間をおいて再試行してください。", null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: token);
        var releases = json.RootElement;
        if (releases.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("GitHub Releases APIの応答形式が不正です。");

        var candidates = releases.EnumerateArray()
            .Where(x => x.TryGetProperty("draft", out var draft) && !draft.GetBoolean())
            .Where(x => x.TryGetProperty("tag_name", out var tagElement) && !string.IsNullOrWhiteSpace(tagElement.GetString()))
            .Select(x => new
            {
                Release = x,
                Tag = x.GetProperty("tag_name").GetString()!,
                HasVersion = Version.TryParse(x.GetProperty("tag_name").GetString()!.TrimStart('v', 'V'), out _),
                Version = Version.TryParse(x.GetProperty("tag_name").GetString()!.TrimStart('v', 'V'), out var parsedVersion) ? parsedVersion : null
            })
            .Where(x => x.HasVersion && x.Version is not null)
            .OrderByDescending(x => x.Version)
            .ToArray();

        if (candidates.Length == 0)
        {
            LastCheckMessage = "公開済みのアップデートはまだありません。GitHub Releasesでリリースを公開してください。";
            status?.Report(LastCheckMessage);
            return null;
        }

        var current = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0);
        var selected = candidates
            .Where(x => x.Version! > current)
            .Select(x => new
            {
                x.Release, x.Tag, Version = x.Version!,
                Assets = x.Release.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array
                    ? assets.EnumerateArray().ToArray()
                    : Array.Empty<JsonElement>()
            })
            .Select(x => new
            {
                x.Release, x.Tag, x.Version, x.Assets,
                Asset = x.Assets.FirstOrDefault(a =>
                    a.TryGetProperty("name", out var name) &&
                    string.Equals(name.GetString(), AssetName, StringComparison.OrdinalIgnoreCase))
            })
            .FirstOrDefault(x => x.Asset.ValueKind != JsonValueKind.Undefined);

        if (selected is null)
        {
            var newest = candidates.First();
            string available = newest.Release.TryGetProperty("assets", out var newestAssets) && newestAssets.ValueKind == JsonValueKind.Array
                ? string.Join(", ", newestAssets.EnumerateArray().Select(a => a.TryGetProperty("name", out var n) ? n.GetString() : null).Where(n => !string.IsNullOrWhiteSpace(n)))
                : "(アセット情報なし)";
            throw new FileNotFoundException(
                $"最新リリース {newest.Tag} から {AssetName} を確認できませんでした。GitHub APIが返したアセット: {available}");
        }

        string tag = selected.Tag;
        Version latest = selected.Version;
        JsonElement asset = selected.Asset;
        string? downloadUrl = asset.TryGetProperty("browser_download_url", out var downloadElement)
            ? downloadElement.GetString()
            : null;
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("アップデートのダウンロードURLが不正です。");

        status?.Report($"バージョン {latest} をダウンロード中...");
        string zip = await DownloadAssetWithRetryAsync(uri, latest, status, token);

        LastCheckMessage = $"バージョン {latest} をダウンロードしました。";
        status?.Report(LastCheckMessage);
        return zip;
    }

    public static void ApplyAfterExit(string zip)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("EXEの場所を取得できません。");
        int pid = Environment.ProcessId;
        string install = AppContext.BaseDirectory;
        string script = Path.Combine(Path.GetTempPath(), $"marumover-update-{Guid.NewGuid():N}.ps1");
        string ps = @"
param($ProcessIdToWait,$Zip,$Install,$Exe)
$ErrorActionPreference = 'Stop'
$logDir = Join-Path $env:LOCALAPPDATA 'MaruMover'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$logFile = Join-Path $logDir 'update.log'
function Write-Log([string]$Message) {
  Add-Content -LiteralPath $logFile -Value ('[' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '] ' + $Message)
}
$stage = Join-Path $env:TEMP ('MaruMover-stage-' + [guid]::NewGuid().ToString())
$backup = Join-Path $env:TEMP ('MaruMover-backup-' + [guid]::NewGuid().ToString())
$success = $false
try {
  Write-Log 'Updater started.'
  Write-Log ('Install=' + $Install)
  Write-Log ('Zip=' + $Zip)
  Wait-Process -Id $ProcessIdToWait -Timeout 60 -ErrorAction SilentlyContinue
  if (!(Test-Path -LiteralPath $Zip -PathType Leaf)) { throw 'ダウンロードしたZIPファイルが見つかりません。' }

  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
  try {
    foreach ($entry in $archive.Entries) {
      $target = [IO.Path]::GetFullPath((Join-Path $stage $entry.FullName))
      $root = [IO.Path]::GetFullPath($stage) + [IO.Path]::DirectorySeparatorChar
      if (!$target.StartsWith($root,[StringComparison]::OrdinalIgnoreCase)) { throw 'ZIP内に不正なパスがあります。' }
    }
  } finally { $archive.Dispose() }

  Expand-Archive -LiteralPath $Zip -DestinationPath $stage -Force
  $files = @(Get-ChildItem -LiteralPath $stage -File -Recurse)
  if ($files.Count -eq 0) { throw 'ZIP内に更新ファイルがありません。' }
  New-Item -ItemType Directory -Force -Path $backup | Out-Null
  $copied = 0
  foreach ($file in $files) {
    $rel = $file.FullName.Substring($stage.Length).TrimStart([IO.Path]::DirectorySeparatorChar)
    if ($rel -ieq 'appsettings.json') { continue }
    $dest = Join-Path $Install $rel
    $old = Join-Path $backup $rel
    New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
    if (Test-Path -LiteralPath $dest -PathType Leaf) {
      New-Item -ItemType Directory -Force -Path (Split-Path $old) | Out-Null
      Copy-Item -LiteralPath $dest -Destination $old -Force
    }
    Copy-Item -LiteralPath $file.FullName -Destination $dest -Force
    $copied++
  }
  if (!(Test-Path -LiteralPath $Exe -PathType Leaf)) { throw '更新後の実行ファイルが見つかりません。' }
  Write-Log ('Copied files=' + $copied)
  Start-Process -FilePath $Exe -WorkingDirectory $Install
  $success = $true
  Write-Log 'Update completed and application restarted.'
  Remove-Item $backup -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item $Zip -Force -ErrorAction SilentlyContinue
} catch {
  $message = $_.Exception.Message
  Write-Log ('ERROR: ' + $message)
  if (Test-Path -LiteralPath $backup) {
    try {
      Get-ChildItem -LiteralPath $backup -File -Recurse | ForEach-Object {
        $rel = $_.FullName.Substring($backup.Length).TrimStart([IO.Path]::DirectorySeparatorChar)
        $dest = Join-Path $Install $rel
        New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $dest -Force
      }
      Write-Log 'Backup restoration attempted.'
    } catch { Write-Log ('ROLLBACK ERROR: ' + $_.Exception.Message) }
  }
  Add-Type -AssemblyName PresentationFramework
  [System.Windows.MessageBox]::Show(('アップデートに失敗しました。' + [Environment]::NewLine + $message + [Environment]::NewLine + 'ログ: ' + $logFile),'まとめるくんと移すくん')
} finally {
  Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
  if ($success) { Remove-Item $PSCommandPath -Force -ErrorAction SilentlyContinue }
}
";
        File.WriteAllText(script, ps);
        string args = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\" -ProcessIdToWait {pid} -Zip \"{zip}\" -Install \"{install}\" -Exe \"{exe}\"";
        Process.Start(new ProcessStartInfo("powershell.exe", args)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        });
        Application.Exit();
    }
}

using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace MaruMover;

internal sealed class Updater
{
    private const string ReleasesApi = "https://api.github.com/repos/Altice-kun/marge-and-mover/releases/latest";
    private const string AssetName = "MaruMover-win-x64.zip";
    private static readonly HttpClient Client = new();
    static Updater() => Client.DefaultRequestHeaders.UserAgent.ParseAdd("MaruMover-Updater/1.0");

    public async Task<string?> DownloadUpdateAsync(IProgress<string>? status = null, CancellationToken token = default)
    {
        using var response = await Client.GetAsync(ReleasesApi,token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var root=json.RootElement;
        string tag=root.GetProperty("tag_name").GetString() ?? "";
        if(!Version.TryParse(tag.TrimStart('v','V'),out var latest)) throw new InvalidDataException("Releaseのバージョンが不正です。");
        var current=Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1,0);
        if(latest<=current) return null;
        var asset=root.GetProperty("assets").EnumerateArray().FirstOrDefault(x=>x.GetProperty("name").GetString()==AssetName);
        if(asset.ValueKind==JsonValueKind.Undefined) throw new FileNotFoundException($"Releaseに {AssetName} がありません。");
        status?.Report($"バージョン {latest} をダウンロード中...");
        byte[] data=await Client.GetByteArrayAsync(asset.GetProperty("browser_download_url").GetString()!,token);
        string zip=Path.Combine(Path.GetTempPath(),$"marumover-{Guid.NewGuid():N}.zip");
        await File.WriteAllBytesAsync(zip,data,token);
        return zip;
    }

    public static void ApplyAfterExit(string zip)
    {
        string exe=Environment.ProcessPath ?? throw new InvalidOperationException("EXEの場所を取得できません。");
        int pid=Environment.ProcessId;
        string install=AppContext.BaseDirectory;
        string script=Path.Combine(Path.GetTempPath(),$"marumover-update-{Guid.NewGuid():N}.ps1");
        string ps=@"
param($PidToWait,$Zip,$Install,$Exe)
try {
  Wait-Process -Id $PidToWait -ErrorAction SilentlyContinue
  $stage = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
  Expand-Archive -LiteralPath $Zip -DestinationPath $stage -Force
  Get-ChildItem -LiteralPath $stage -File -Recurse | ForEach-Object {
    $rel = $_.FullName.Substring($stage.Length).TrimStart([IO.Path]::DirectorySeparatorChar)
    if ($rel -ieq 'appsettings.json') { return }
    $dest = Join-Path $Install $rel
    New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $dest -Force
  }
  Remove-Item $stage -Recurse -Force
  Remove-Item $Zip -Force
  Start-Process -FilePath $Exe
} catch {
  Add-Type -AssemblyName PresentationFramework
  [System.Windows.MessageBox]::Show('アップデートに失敗しました: ' + $_.Exception.Message)
}
";
        File.WriteAllText(script,ps);
        string args=$"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -PidToWait {pid} -Zip \"{zip}\" -Install \"{install}\" -Exe \"{exe}\"";
        Process.Start(new ProcessStartInfo("powershell.exe",args){UseShellExecute=false,CreateNoWindow=true});
        Application.Exit();
    }
}

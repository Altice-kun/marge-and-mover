using System.Globalization;
using System.Text.Json;

namespace MaruMover;

internal static class Localization
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaruMover");
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
    private static readonly Dictionary<string, Dictionary<string, string>> Texts = new()
    {
        ["ja"] = new()
        {
            ["app.title"] = "まとめるくんと移すくん",
            ["source"] = "移動元", ["destination"] = "移動先", ["browse"] = "参照...",
            ["extensions"] = "対象拡張子", ["options"] = "オプション",
            ["recursive"] = "サブフォルダーも含める", ["move"] = "移動", ["copy"] = "コピー",
            ["run"] = "実行", ["undo"] = "元に戻す", ["update"] = "アップデート確認",
            ["language"] = "表示言語", ["ready"] = "移動元と移動先を指定してください。",
            ["merge_dir"] = "元ディレクトリ名で区切る", ["merge_content"] = "内容から見出しを生成",
            ["same_folder"] = "移動元と移動先が同じ場合は自動まとめモード"
        },
        ["en"] = new()
        {
            ["app.title"] = "Merge & Move",
            ["source"] = "Source", ["destination"] = "Destination", ["browse"] = "Browse...",
            ["extensions"] = "File extensions", ["options"] = "Options",
            ["recursive"] = "Include subfolders", ["move"] = "Move", ["copy"] = "Copy",
            ["run"] = "Run", ["undo"] = "Undo", ["update"] = "Check for updates",
            ["language"] = "Language", ["ready"] = "Choose a source and destination folder.",
            ["merge_dir"] = "Separate by source folder", ["merge_content"] = "Generate headings from content",
            ["same_folder"] = "Same source and destination enables merge mode automatically"
        }
    };

    public static string CurrentLanguage { get; private set; } = LoadLanguage();
    public static string Get(string key) =>
        Texts.TryGetValue(CurrentLanguage, out var pack) && pack.TryGetValue(key, out var value)
            ? value
            : Texts["en"].TryGetValue(key, out value) ? value : key;

    public static IReadOnlyList<CultureInfo> GetLanguages()
    {
        // .NET's installed neutral cultures provide a broad, runtime-native language catalog.
        return CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .Where(c => !string.IsNullOrWhiteSpace(c.Name) && c.Name != "iv")
            .GroupBy(c => c.TwoLetterISOLanguageName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(c => c.Name.Contains('-') ? 1 : 0).First())
            .OrderBy(c => c.EnglishName)
            .ToArray();
    }

    public static void SetLanguage(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        CurrentLanguage = culture.TwoLetterISOLanguageName.Equals("ja", StringComparison.OrdinalIgnoreCase) ? "ja" : "en";
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings { Culture = culture.Name }));
        }
        catch { }
    }

    private static string LoadLanguage()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath));
                if (!string.IsNullOrWhiteSpace(settings?.Culture))
                    return CultureInfo.GetCultureInfo(settings.Culture).TwoLetterISOLanguageName == "ja" ? "ja" : "en";
            }
        }
        catch { }
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja" ? "ja" : "en";
    }

    private sealed class Settings { public string? Culture { get; set; } }
}

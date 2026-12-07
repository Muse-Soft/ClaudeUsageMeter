using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ClaudeUsageMeter;

/// <summary>Đa ngôn ngữ. Ngôn ngữ dựng sẵn nằm trong Languages.cs; có thể thêm/ghi đè bằng
/// %LOCALAPPDATA%\AI-Tools\ClaudeUsage\lang\&lt;mã&gt;.json (khoá thiếu sẽ lấy từ tiếng Anh).</summary>
public static class Loc
{
    static readonly Dictionary<string, string> En = Languages.All["en"];
    static Dictionary<string, string> _cur = En;
    public static string Code { get; private set; } = "en";

    public static string LangDir => Path.Combine(Settings.Dir, "lang");

    public static string T(string key) =>
        _cur.TryGetValue(key, out var v) ? v : En.TryGetValue(key, out v) ? v : key;

    public static string F(string key, params object[] args)
    {
        try { return string.Format(CultureInfo.InvariantCulture, T(key), args); }
        catch (FormatException) { return T(key); }
    }

    /// <summary>"auto" = theo ngôn ngữ Windows.</summary>
    public static void Set(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code == "auto")
        {
            var two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            code = Available().Any(a => a.Code == two) ? two : "en";
        }
        Code = code;
        var dict = new Dictionary<string, string>();
        if (Languages.All.TryGetValue(code, out var builtin)) foreach (var kv in builtin) dict[kv.Key] = kv.Value;
        var file = Path.Combine(LangDir, code + ".json");
        try
        {
            if (File.Exists(file))
            {
                var ext = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
                if (ext != null) foreach (var kv in ext) dict[kv.Key] = kv.Value;
            }
        }
        catch { }
        _cur = dict.Count > 0 ? dict : En;
    }

    public static List<(string Code, string Name)> Available()
    {
        var list = new Dictionary<string, string>();
        foreach (var kv in Languages.All) list[kv.Key] = kv.Value["lang.name"];
        try
        {
            if (Directory.Exists(LangDir))
                foreach (var f in Directory.GetFiles(LangDir, "*.json"))
                {
                    var code = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    string name = list.TryGetValue(code, out var n) ? n : code;
                    try
                    {
                        var ext = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f));
                        if (ext != null && ext.TryGetValue("lang.name", out var nn)) name = nn;
                    }
                    catch { }
                    list[code] = name;
                }
        }
        catch { }
        return list.Select(kv => (kv.Key, kv.Value)).ToList();
    }
}

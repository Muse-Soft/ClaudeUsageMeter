using System;
using System.IO;

namespace ClaudeUsageMeter;

/// <summary>Đọc file .env đơn giản (KEY=VALUE, # là ghi chú). Chỉ nhận biến có tiền tố CLAUDE_USAGE_,
/// và không ghi đè biến đã có trong môi trường. Tìm ở: thư mục cấu hình của app, rồi cạnh file exe.</summary>
public static class EnvFile
{
    const string Prefix = "CLAUDE_USAGE_";

    public static void Load()
    {
        foreach (var dir in new[] { Settings.Dir, AppContext.BaseDirectory })
        {
            try
            {
                var path = Path.Combine(dir, ".env");
                if (!File.Exists(path)) continue;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line[..eq].Trim();
                    var val = line[(eq + 1)..].Trim().Trim('"', '\'');
                    if (!key.StartsWith(Prefix, StringComparison.Ordinal) || val.Length == 0) continue;
                    if (Environment.GetEnvironmentVariable(key) is null) Environment.SetEnvironmentVariable(key, val);
                }
            }
            catch { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeUsageMeter;

/// <summary>Trạng thái cảnh báo của một khung (5h hoặc 7 ngày) để không báo lặp lại trong cùng chu kỳ.</summary>
public sealed class WindowAlertState
{
    public DateTimeOffset? Reset { get; set; }
    public List<int> Fired { get; set; } = new();
}

public sealed class AlertState
{
    public WindowAlertState Session { get; set; } = new();
    public WindowAlertState Week { get; set; } = new();
}

public sealed class AccountConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Tên hiển thị (trống = lấy từ email, rồi đến "Tài khoản mặc định").</summary>
    public string? Name { get; set; }
    public string? Email { get; set; }
    /// <summary>Thư mục cấu hình Claude (CLAUDE_CONFIG_DIR). null = mặc định (~/.claude).</summary>
    public string? ConfigDir { get; set; }
    /// <summary>Ngày thanh toán hằng tháng (1..31). null = không hiện.</summary>
    public int? BillingDay { get; set; }
    public UsageSnapshot? Last { get; set; }
    public AlertState Alert { get; set; } = new();
}

public sealed class Settings
{
    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI-Tools", "ClaudeUsage");
    static string FilePath => Path.Combine(Dir, "settings.json");

    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Topmost { get; set; } = true;
    /// <summary>Độ đặc của nền (0..1). Chữ và vòng luôn rõ nét.</summary>
    public double BackgroundOpacity { get; set; } = 0.55;
    /// <summary>Chu kỳ tự gọi lại claude CLI (phút).</summary>
    public int RefreshMinutes { get; set; } = 10;
    /// <summary>Đường dẫn claude.exe tuỳ chỉnh (trống = tự tìm).</summary>
    public string? ClaudePath { get; set; }
    public bool StartupInitialized { get; set; }

    /// <summary>"auto" = theo Windows, hoặc mã ngôn ngữ: vi, en, zh, ja, ko, es...</summary>
    public string Language { get; set; } = "auto";
    public bool AutoHideFullscreen { get; set; } = true;
    public bool AlertsEnabled { get; set; } = true;
    public bool AlertOnReset { get; set; } = true;
    /// <summary>Các mốc % dùng để cảnh báo.</summary>
    public List<int> AlertThresholds { get; set; } = new() { 75, 90 };

    public List<AccountConfig> Accounts { get; set; } = new();

    // --- Trường cũ (trước khi có nhiều tài khoản): chỉ đọc để chuyển sang tài khoản mặc định ---
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? BillingDay { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public UsageSnapshot? Last { get; set; }

    public static Settings Load()
    {
        Settings s;
        try { s = File.Exists(FilePath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { s = new(); }

        if (s.Accounts.Count == 0)
            s.Accounts.Add(new AccountConfig { BillingDay = s.BillingDay, Last = s.Last });
        s.BillingDay = null; s.Last = null;
        if (s.AlertThresholds.Count == 0) s.AlertThresholds = new() { 75, 90 };
        s.AlertThresholds = s.AlertThresholds.Where(t => t is > 0 and <= 100).Distinct().OrderBy(t => t).ToList();
        return s;
    }

    /// <summary>Chế độ demo/snapshot: không ghi file.</summary>
    [JsonIgnore] public bool Ephemeral { get; set; }

    public void Save()
    {
        if (Ephemeral) return;
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

using System;
using System.IO;
using Microsoft.Win32;

namespace ClaudeUsageMeter;

/// <summary>Bật/tắt khởi động cùng Windows qua HKCU\...\Run (không cần quyền admin).</summary>
public static class Startup
{
    const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "ClaudeUsageMeter";

    static string? ExePath
    {
        get
        {
            var p = Environment.ProcessPath;
            if (p is null || Path.GetFileNameWithoutExtension(p).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) return null;
            return p;
        }
    }

    public static bool IsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(KeyPath);
        return k?.GetValue(ValueName) is string;
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(KeyPath, true) ?? Registry.CurrentUser.CreateSubKey(KeyPath);
        if (on && ExePath is { } exe) k.SetValue(ValueName, "\"" + exe + "\"");
        else k.DeleteValue(ValueName, false);
    }
}

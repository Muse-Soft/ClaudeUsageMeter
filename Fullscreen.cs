using System;
using System.Runtime.InteropServices;
using System.Text;

namespace ClaudeUsageMeter;

/// <summary>Phát hiện cửa sổ phía trước đang phủ kín cả màn hình chứa widget (game, video, trình chiếu...).</summary>
public static class Fullscreen
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);

    static readonly string[] ShellClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    public static bool IsActive(IntPtr widget)
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == widget) return false;
            if (!IsWindowVisible(fg) || IsIconic(fg)) return false;

            var sb = new StringBuilder(64);
            GetClassName(fg, sb, sb.Capacity);
            if (Array.IndexOf(ShellClasses, sb.ToString()) >= 0) return false;

            const uint NEAREST = 2;
            var mon = MonitorFromWindow(fg, NEAREST);
            if (mon != MonitorFromWindow(widget, NEAREST)) return false; // chỉ quan tâm màn hình chứa widget

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi) || !GetWindowRect(fg, out var r)) return false;
            return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top &&
                   r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
        }
        catch { return false; }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace ClaudeUsageMeter;

public sealed class MainWindow : Window
{
    sealed class MenuEntry
    {
        public string Text = ""; public Action? Click; public bool Checked; public bool Sep; public List<MenuEntry>? Sub;
        public static MenuEntry Separator() => new() { Sep = true };
    }

    readonly Settings _settings;
    readonly bool _demo;
    readonly List<AccountView> _accounts = new();
    readonly StackPanel _accountsPanel = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock _status = Ui.Text(10, false, "#8A93A6");
    readonly Button _refresh;
    readonly Border _frame;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly DispatcherTimer _fsTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly WinForms.NotifyIcon _tray = new();
    readonly Drawing.Bitmap? _logo;

    DateTimeOffset _lastAttempt = DateTimeOffset.MinValue;
    bool _busy, _lastOk = true, _freshOnce, _autoHidden, _userHidden;
    string? _claudePath;
    string _iconKey = "";

    public MainWindow() : this(null, false) { }

    /// <param name="demo">true: dữ liệu giả, không tray/timer/CLI/ghi file (dùng cho --snapshot).</param>
    public MainWindow(Settings? injected, bool demo)
    {
        _settings = injected ?? Settings.Load(); _demo = demo;
        Loc.Set(_settings.Language);

        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; SizeToContent = SizeToContent.WidthAndHeight;
        ShowActivated = false; Topmost = _settings.Topmost; Title = "Claude Usage";

        _logo = LoadLogo();
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute)); } catch { }

        // --- hàng trên: trạng thái nhỏ + nút Refresh ---
        _refresh = new Button
        {
            Content = "⟳", Width = 24, Height = 22, Padding = new Thickness(0), Cursor = Cursors.Hand,
            Foreground = Brushes.White, FontSize = 14, BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Template = RoundButtonTemplate(),
        };
        _refresh.Click += async (_, _) => await RefreshAsync();
        _status.HorizontalAlignment = HorizontalAlignment.Left; _status.TextAlignment = TextAlignment.Left;
        _status.TextWrapping = TextWrapping.NoWrap; _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.VerticalAlignment = VerticalAlignment.Center; _status.Margin = new Thickness(2, 0, 6, 0);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4), LastChildFill = true };
        DockPanel.SetDock(_refresh, Dock.Right);
        header.Children.Add(_refresh); header.Children.Add(_status);

        var stack = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };
        stack.Children.Add(header); stack.Children.Add(_accountsPanel);

        _frame = new Border
        {
            Margin = new Thickness(6), CornerRadius = new CornerRadius(14),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.45 },
            Child = stack,
        };
        ApplyBackground();
        Content = _frame;
        Deactivated += (_, _) => Reassert();

        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not ButtonBase) { try { DragMove(); } catch { } SavePosition(); } };

        var ctx = new ContextMenu();
        ContextMenu = ctx;
        ContextMenuOpening += (_, _) => { ctx.Items.Clear(); FillWpf(ctx.Items, BuildModel()); };

        BuildAccounts();
        if (!_demo) BuildTray();

        Loaded += (_, _) =>
        {
            if (_demo) return;
            Place();
            if (!_settings.StartupInitialized) // lần chạy đầu: tự bật khởi động cùng Windows
            {
                try { Startup.Set(true); } catch { }
                _settings.StartupInitialized = true; _settings.Save();
            }
            RenderAll();
            _timer.Tick += (_, _) => OnTick();
            _timer.Start();
            _fsTimer.Tick += (_, _) => OnFullscreenTick();
            _fsTimer.Start();
            _ = RefreshAsync();
        };
        Closed += (_, _) => { _tray.Visible = false; _tray.Dispose(); };
    }

    // ---------------- Snapshot (dữ liệu giả) ----------------
    /// <summary>Render widget với dữ liệu minh hoạ ra PNG (không cần màn hình, không đụng cấu hình thật).</summary>
    public static void SaveDemoSnapshot(string path, string lang, int accounts, double bgOpacity, string? errorKey = null)
    {
        var now = DateTimeOffset.Now;
        UsageSnapshot Snap(double sp, TimeSpan sRemain, double wp, TimeSpan wRemain) => new(
            new UsageWindow(sp, now + sRemain, UsageClient.SessionLength), new UsageWindow(wp, now + wRemain, UsageClient.WeekLength), now);
        var st = new Settings { Ephemeral = true, Language = lang, BackgroundOpacity = bgOpacity, Accounts = new() };
        st.Accounts.Add(new AccountConfig { Name = "Personal", BillingDay = (now.Day + 2) % 28 + 1, Last = Snap(47, TimeSpan.FromHours(2.7), 22, TimeSpan.FromDays(3.6)) });
        if (accounts > 1) st.Accounts.Add(new AccountConfig { Name = "Work", BillingDay = 21, Last = Snap(83, TimeSpan.FromHours(4), 61, TimeSpan.FromDays(5)) });

        var w = new MainWindow(st, true);
        w._freshOnce = true;
        if (errorKey != null) foreach (var a in w._accounts) { a.Error = errorKey; a.ErrorKey = errorKey; }
        w.RenderAll();
        var f = w._frame;
        f.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        f.Arrange(new Rect(f.DesiredSize));
        f.UpdateLayout();
        const double dpi = 192, k = dpi / 96;
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(f.DesiredSize.Width * k), (int)Math.Ceiling(f.DesiredSize.Height * k), dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(f);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) enc.Save(fs);
        w._tray.Dispose();
    }

    // ---------------- Tài khoản ----------------
    void BuildAccounts()
    {
        _accountsPanel.Children.Clear(); _accounts.Clear();
        foreach (var cfg in _settings.Accounts)
        {
            var v = new AccountView(cfg);
            _accounts.Add(v); _accountsPanel.Children.Add(v.Root);
        }
    }

    bool Multi => _accounts.Count > 1;

    async void AddAccount()
    {
        try
        {
            using var dlg = new WinForms.FolderBrowserDialog { Description = Loc.T("acct.pick"), UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog() != WinForms.DialogResult.OK) return;
            var dir = dlg.SelectedPath;

            var exe = FindExe();
            var auth = await Task.Run(() => UsageClient.AuthStatusAsync(exe, dir));
            if (!auth.LoggedIn) { MessageBox.Show(Loc.T("acct.nologin"), "Claude Usage", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            bool dup = _settings.Accounts.Any(a =>
                (a.ConfigDir != null && string.Equals(Path.GetFullPath(a.ConfigDir), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) ||
                (auth.Email != null && string.Equals(a.Email, auth.Email, StringComparison.OrdinalIgnoreCase)));
            if (dup) { MessageBox.Show(Loc.T("acct.dup"), "Claude Usage", MessageBoxButton.OK, MessageBoxImage.Information); return; }

            _settings.Accounts.Add(new AccountConfig { ConfigDir = dir, Email = auth.Email });
            _settings.Save();
            BuildAccounts(); RenderAll(); KeepOnScreenSoon();
            _ = RefreshAsync();
        }
        catch (Exception ex) { MessageBox.Show(Loc.F("acct.err", ex.Message), "Claude Usage", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void RemoveAccount(AccountConfig cfg)
    {
        if (_settings.Accounts.Count <= 1) return;
        _settings.Accounts.Remove(cfg); _settings.Save();
        BuildAccounts(); RenderAll(); KeepOnScreenSoon();
    }

    string FindExe()
    {
        if (_claudePath is null || !File.Exists(_claudePath))
            _claudePath = UsageClient.FindClaude(_settings.ClaudePath) ?? throw new FileNotFoundException(Loc.T("err.noclaude"));
        return _claudePath;
    }

    // ---------------- Làm mới ----------------
    void OnTick()
    {
        var now = DateTimeOffset.Now;
        RenderAll(); // cập nhật đếm ngược cục bộ, không gọi CLI
        Reassert();
        if (_busy) return;
        var interval = TimeSpan.FromMinutes(Math.Max(1, _settings.RefreshMinutes));
        var since = now - _lastAttempt;
        bool due = _lastOk ? since >= interval : since >= TimeSpan.FromMinutes(1);
        bool resetPassed = since >= TimeSpan.FromSeconds(30) && _accounts.Any(a => a.Snap is { } s &&
            (Passed(s.Session, s.FetchedAt, now) || Passed(s.Week, s.FetchedAt, now)));
        if (due || resetPassed) _ = RefreshAsync();
    }

    static bool Passed(UsageWindow? w, DateTimeOffset fetched, DateTimeOffset now) =>
        w?.ResetAt is { } r && r <= now && fetched < r;

    async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true; _lastAttempt = DateTimeOffset.Now;
        _refresh.IsEnabled = false; UpdateStatus();
        var alerts = new List<AlertMessage>();
        bool allOk = true;
        try
        {
            string exe;
            try { exe = FindExe(); }
            catch (Exception ex) { _claudePath = null; allOk = false; foreach (var a in _accounts) { a.Error = ex.Message; a.ErrorKey = UsageClient.StatusKey(ex); } return; }

            foreach (var a in _accounts.ToList())
            {
                try
                {
                    if (a.Config.Email is null)
                    {
                        try { var info = await Task.Run(() => UsageClient.AuthStatusAsync(exe, a.Config.ConfigDir)); if (info.Email != null) a.Config.Email = info.Email; }
                        catch { }
                    }
                    var snap = await Task.Run(() => UsageClient.FetchAsync(exe, a.Config.ConfigDir));
                    a.Snap = snap; a.Error = null; a.Config.Last = snap;
                    _freshOnce = true;
                    alerts.AddRange(AlertEngine.Evaluate(a.Config, snap, _settings, Multi, a.DisplayName));
                }
                catch (Exception ex) { a.Error = ex.Message; a.ErrorKey = UsageClient.StatusKey(ex); allOk = false; }
            }
            _settings.Save();
        }
        finally
        {
            _busy = false; _lastOk = allOk; _refresh.IsEnabled = true;
            RenderAll();
        }
        Notify(alerts);
    }

    void Notify(List<AlertMessage> alerts)
    {
        if (alerts.Count == 0) return;
        try
        {
            if (alerts.Count == 1) _tray.ShowBalloonTip(10000, alerts[0].Title, alerts[0].Body, WinForms.ToolTipIcon.Warning);
            else _tray.ShowBalloonTip(10000, "Claude", string.Join("\n", alerts.Select(a => a.Title + " — " + a.Body)), WinForms.ToolTipIcon.Warning);
        }
        catch { }
    }

    // ---------------- Hiển thị ----------------
    void RenderAll()
    {
        var now = DateTimeOffset.Now;
        _refresh.ToolTip = Loc.T("btn.tip");
        foreach (var a in _accounts) a.Render(now, Multi);
        UpdateStatus();
        UpdateTray(now);
    }

    void UpdateStatus()
    {
        var errs = _accounts.Where(a => a.Error != null).ToList();
        var newest = _accounts.Where(a => a.Snap != null).Select(a => a.Snap!.FetchedAt).DefaultIfEmpty().Max();
        string text; bool error = false; string tip = Loc.F("st.tip", _settings.RefreshMinutes);
        if (_busy) text = Loc.T("st.busy");
        else if (errs.Count > 0)
        {
            // nguyên nhân ngắn gọn + lúc lấy được số liệu đang hiển thị
            text = (Multi ? errs[0].DisplayName + ": " : "") + Loc.T(errs[0].ErrorKey); error = true;
            if (newest != default)
                text += " · " + newest.ToString(newest.Date == DateTimeOffset.Now.Date ? "HH:mm" : "dd/MM HH:mm");
            tip = string.Join("\n", errs.Select(a => (Multi ? a.DisplayName + ": " : "") + a.Error));
        }
        else if (newest == default) text = "";
        else text = Loc.F(_freshOnce ? "st.ok" : "st.old", newest.ToString("HH:mm"));
        _status.Text = text; _status.ToolTip = tip;
        _status.Foreground = Ui.Brush(error ? "#FF8A8E" : "#8A93A6");
    }

    // ---------------- Vị trí ----------------
    void Place()
    {
        var wa = SystemParameters.WorkArea;
        double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
        double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
        if (_settings.Left is { } l && _settings.Top is { } t && l > vl - 20 && l < vl + vw - 60 && t > vt - 20 && t < vt + vh - 60)
        { Left = l; Top = t; }
        else { Left = wa.Right - ActualWidth - 8; Top = wa.Bottom - ActualHeight - 8; }
        KeepOnScreen();
    }

    /// <summary>Sau khi đổi kích thước (thêm/xoá tài khoản), kéo widget lại vào vùng làm việc của màn hình đang chứa nó.</summary>
    void KeepOnScreenSoon() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(KeepOnScreen));

    void KeepOnScreen()
    {
        try
        {
            var src = PresentationSource.FromVisual(this);
            double sx = src?.CompositionTarget?.TransformToDevice.M11 ?? 1, sy = src?.CompositionTarget?.TransformToDevice.M22 ?? 1;
            double l = Left * sx, t = Top * sy, w = ActualWidth * sx, h = ActualHeight * sy;
            var wa = WinForms.Screen.FromRectangle(new Drawing.Rectangle((int)l, (int)t, Math.Max(1, (int)w), Math.Max(1, (int)h))).WorkingArea;
            if (l + w > wa.Right) l = wa.Right - w - 4;
            if (t + h > wa.Bottom) t = wa.Bottom - h - 4;
            if (l < wa.Left) l = wa.Left;
            if (t < wa.Top) t = wa.Top;
            Left = l / sx; Top = t / sy;
            SavePosition();
        }
        catch { }
    }

    void SavePosition() { _settings.Left = Left; _settings.Top = Top; _settings.Save(); }

    void ApplyBackground()
    {
        // nền bán trong suốt; alpha tối thiểu 1 để vẫn kéo thả được
        var a = (byte)Math.Max(1, Math.Round(Math.Clamp(_settings.BackgroundOpacity, 0, 1) * 255));
        _frame.Background = new SolidColorBrush(Color.FromArgb(a, 0x16, 0x19, 0x20));
    }

    /// <summary>Giữ widget nổi trên mọi cửa sổ khác kể cả khi cửa sổ khác cũng "topmost".</summary>
    void Reassert()
    {
        if (!_settings.Topmost || !IsVisible) return;
        Topmost = false; Topmost = true;
    }

    // ---------------- Tự ẩn khi app toàn màn hình ----------------
    void OnFullscreenTick()
    {
        if (!_settings.AutoHideFullscreen)
        {
            if (_autoHidden) { _autoHidden = false; if (!_userHidden) { Show(); Reassert(); } }
            return;
        }
        var h = new WindowInteropHelper(this).EnsureHandle();
        bool fs = Fullscreen.IsActive(h);
        if (fs && IsVisible && !_autoHidden) { _autoHidden = true; Hide(); }
        else if (!fs && _autoHidden)
        {
            _autoHidden = false;
            if (!_userHidden) { Show(); Reassert(); }
        }
    }

    void ToggleVisible()
    {
        if (IsVisible) { Hide(); _userHidden = true; _autoHidden = false; }
        else { Show(); _userHidden = false; Reassert(); }
    }

    // ---------------- Menu (dùng chung cho chuột phải và khay hệ thống) ----------------
    List<MenuEntry> BuildModel()
    {
        var m = new List<MenuEntry>
        {
            new() { Text = Loc.T("m.refresh"), Click = () => _ = RefreshAsync() },
            new() { Text = Loc.T("m.show"), Click = ToggleVisible },
            MenuEntry.Separator(),
            new() { Text = Loc.T("m.top"), Checked = _settings.Topmost, Click = () => { _settings.Topmost = !_settings.Topmost; Topmost = _settings.Topmost; _settings.Save(); } },
        };

        var bg = new MenuEntry { Text = Loc.T("m.bg"), Sub = new() };
        foreach (var v in new[] { 1.0, 0.8, 0.6, 0.4, 0.2, 0.0 })
        {
            var val = v;
            bg.Sub.Add(new() { Text = val == 0 ? Loc.T("m.bg0") : $"{val * 100:0}%", Checked = Math.Abs(_settings.BackgroundOpacity - val) < 0.05,
                Click = () => { _settings.BackgroundOpacity = val; _settings.Save(); ApplyBackground(); } });
        }
        m.Add(bg);

        m.Add(new() { Text = Loc.T("m.autohide"), Checked = _settings.AutoHideFullscreen, Click = () => { _settings.AutoHideFullscreen = !_settings.AutoHideFullscreen; _settings.Save(); } });
        var th = string.Join(" · ", _settings.AlertThresholds.Select(t => t + "%"));
        m.Add(new() { Text = Loc.F("m.alerts", th), Checked = _settings.AlertsEnabled, Click = () => { _settings.AlertsEnabled = !_settings.AlertsEnabled; _settings.Save(); } });
        m.Add(new() { Text = Loc.T("m.alertreset"), Checked = _settings.AlertOnReset, Click = () => { _settings.AlertOnReset = !_settings.AlertOnReset; _settings.Save(); } });
        m.Add(MenuEntry.Separator());

        var acc = new MenuEntry { Text = Loc.T("m.acct"), Sub = new() };
        acc.Sub.Add(new() { Text = Loc.T("m.add"), Click = AddAccount });
        if (_accounts.Count > 1)
        {
            acc.Sub.Add(MenuEntry.Separator());
            foreach (var a in _accounts.ToList())
            {
                var v = a;
                acc.Sub.Add(new() { Text = Loc.F("m.remove", v.DisplayName), Click = () => RemoveAccount(v.Config) });
            }
        }
        m.Add(acc);

        var lang = new MenuEntry { Text = Loc.T("m.lang"), Sub = new() };
        lang.Sub.Add(new() { Text = Loc.T("m.auto"), Checked = _settings.Language == "auto", Click = () => SetLanguage("auto") });
        foreach (var (code, name) in Loc.Available())
        {
            var c = code;
            lang.Sub.Add(new() { Text = name, Checked = _settings.Language == c, Click = () => SetLanguage(c) });
        }
        m.Add(lang);

        bool start = false; try { start = Startup.IsEnabled(); } catch { }
        m.Add(new() { Text = Loc.T("m.start"), Checked = start, Click = ToggleStartup });
        m.Add(MenuEntry.Separator());
        m.Add(new() { Text = Loc.T("m.exit"), Click = ExitApp });
        return m;
    }

    void SetLanguage(string code)
    {
        _settings.Language = code; _settings.Save();
        Loc.Set(code);
        RenderAll(); KeepOnScreenSoon();
    }

    void ToggleStartup()
    {
        try { Startup.Set(!Startup.IsEnabled()); }
        catch (Exception ex) { _status.Text = Loc.T("st.err"); _status.ToolTip = Loc.F("startup.err", ex.Message); }
    }

    static void FillWpf(ItemCollection items, List<MenuEntry> model)
    {
        foreach (var e in model)
        {
            if (e.Sep) { items.Add(new Separator()); continue; }
            var mi = new MenuItem { Header = e.Text, IsChecked = e.Checked };
            if (e.Sub != null) FillWpf(mi.Items, e.Sub);
            else { var click = e.Click; mi.Click += (_, _) => click?.Invoke(); }
            items.Add(mi);
        }
    }

    static void FillWin(WinForms.ToolStripItemCollection items, List<MenuEntry> model)
    {
        foreach (var e in model)
        {
            if (e.Sep) { items.Add(new WinForms.ToolStripSeparator()); continue; }
            var mi = new WinForms.ToolStripMenuItem(e.Text) { Checked = e.Checked };
            if (e.Sub != null) FillWin(mi.DropDownItems, e.Sub);
            else { var click = e.Click; mi.Click += (_, _) => click?.Invoke(); }
            items.Add(mi);
        }
    }

    void BuildTray()
    {
        var strip = new WinForms.ContextMenuStrip();
        strip.Opening += (_, _) => { strip.Items.Clear(); FillWin(strip.Items, BuildModel()); };
        _tray.ContextMenuStrip = strip;
        _tray.Text = "Claude Usage";
        _tray.Icon = MakeIcon(null);
        _tray.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) ToggleVisible(); };
        _tray.Visible = true;
    }

    void ExitApp()
    {
        SavePosition();
        _tray.Visible = false;
        Application.Current.Shutdown();
    }

    // ---------------- Icon khay: logo + chấm màu theo nhịp ----------------
    static Drawing.Bitmap? LoadLogo()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png");
            if (s is null) return null;
            using var tmp = new Drawing.Bitmap(s);
            return new Drawing.Bitmap(tmp);
        }
        catch { return null; }
    }

    void UpdateTray(DateTimeOffset now)
    {
        // chấm màu = tình trạng xấu nhất trong mọi tài khoản/khung
        (byte R, byte G, byte B)? worst = null; int worstRank = -1;
        var parts = new List<string>();
        foreach (var a in _accounts)
        {
            var s = a.Snap?.Session; var w = a.Snap?.Week;
            foreach (var win in new[] { s, w })
            {
                if (win is null) continue;
                var c = Palette.ForPace(win.Percent / 100, win.ElapsedFraction(now));
                int rank = c == Palette.Red ? 2 : c == Palette.Amber ? 1 : 0;
                if (rank > worstRank) { worstRank = rank; worst = c; }
            }
            var line = $"5h {(s is null ? "—" : $"{s.Percent:0}%")} · 7d {(w is null ? "—" : $"{w.Percent:0}%")}";
            parts.Add(Multi ? $"{a.DisplayName}: {line}" : line);
        }
        var key = worst is { } k ? $"{k.R},{k.G},{k.B}" : "none";
        if (key != _iconKey)
        {
            _iconKey = key;
            var old = _tray.Icon;
            _tray.Icon = MakeIcon(worst);
            old?.Dispose();
        }
        _tray.Text = Truncate("Claude · " + string.Join(" | ", parts), 63);
    }

    static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    Drawing.Icon MakeIcon((byte R, byte G, byte B)? dot)
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.Clear(Drawing.Color.Transparent);
            if (_logo != null) g.DrawImage(_logo, new Drawing.Rectangle(0, 0, 32, 32));
            if (dot is { } c)
            {
                using var ring = new Drawing.SolidBrush(Drawing.Color.FromArgb(0xEE, 0x16, 0x19, 0x20));
                using var fill = new Drawing.SolidBrush(Drawing.Color.FromArgb(c.R, c.G, c.B));
                g.FillEllipse(ring, 17, 17, 15, 15);
                g.FillEllipse(fill, 19, 19, 11, 11);
            }
        }
        var h = bmp.GetHicon();
        try { return (Drawing.Icon)Drawing.Icon.FromHandle(h).Clone(); } finally { DestroyIcon(h); }
    }

    static ControlTemplate RoundButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        var t = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF))));
        var dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        dis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
        t.Triggers.Add(hover); t.Triggers.Add(dis);
        return t;
    }
}

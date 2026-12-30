using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using I = System.Windows.Input;
using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

class Entry
{
    public string target;
    public string name, path, keys, initials, full, baseName;
    public readonly string[] spellTerms;
    public int rank;
    public M.Imaging.BitmapSource icon;
    static string[] dict =
        new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("pinyin.txt"))
            .ReadToEnd()
            .Replace("\r", "")
            .Split('\n');
    public static string Norm(string s)
    {
        return Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{N}+#]", "");
    }
    public Entry(string n, string p, string aliases = "", int priority = 0)
    {
        name = n;
        path = p;
        target = p;
        rank = priority;
        baseName = Norm(n);
        var words = Regex.Matches(n, @"[A-Z]+(?=[A-Z][a-z]|[^a-zA-Z]|$)|[A-Z]?[a-z]+|[0-9]+");
        if (words.Count >= 2)
            aliases += " " + string.Concat(words.Cast<Match>().Select(m => m.Value[0]));
        keys = " " + string.Join(" ", aliases.Split(' ').Select(Norm)) + " ";
        var a = new StringBuilder();
        var b = new StringBuilder();
        foreach (char c in baseName)
        {
            string v = c >= 19968 && c < 40960 ? dict[c - 19968] : c.ToString();
            a.Append(v[0]);
            b.Append(v);
        }
        initials = a.ToString();
        full = b.ToString();
        spellTerms = new[] { baseName, full, initials }
                         .Concat(keys.Split(' '))
                         .Where(t => t.Length >= 3)
                         .Distinct()
                         .ToArray();
    }
    public bool SameTarget(Entry other)
    {
        return other != null && string.Equals(path, other.path, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(target, other.target, StringComparison.OrdinalIgnoreCase);
    }
    public int Score(string q)
    {
        if (q.Length == 0)
            return rank;
        if (baseName == q || keys.Contains(" " + q + " ") || initials == q || full == q)
            return 1200 + rank;
        if (baseName.StartsWith(q) || initials.StartsWith(q) || full.StartsWith(q) || keys.Contains(" " + q))
            return 800 + rank;
        if (baseName.Contains(q) ||
            (q.Length >= 3 && (initials.Contains(q) || full.Contains(q) || keys.Contains(q))))
            return 500 + rank;
        if (q.Length < 3)
            return -1;
        int i = 0;
        foreach (char c in initials)
            if (c == q[i] && ++i == q.Length)
                return 100 + rank;
        return -1;
    }
}
partial class Shade : Form
{
    [DllImport("user32")]
    static extern bool RegisterHotKey(IntPtr h, int id, int mod, int key);
    [DllImport("user32")]
    static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32")]
    static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32")]
    static extern bool SetProcessDPIAware();
    [DllImport("gdi32")]
    static extern IntPtr CreateRoundRectRgn(int x, int y, int r, int b, int w, int h);
    [DllImport("gdi32")]
    static extern bool DeleteObject(IntPtr h);
    static string data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShadeLauncher");
    static string custom = Path.Combine(data, "apps.tsv"), games = Path.Combine(data, "games.txt");
    const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static List<Entry> Index()
    {
        var list = new List<Entry>();
        Action<string, string, string, int> add = (n, p, k, r) =>
        {
            if (!string.IsNullOrWhiteSpace(n) && File.Exists(p))
                list.Add(new Entry(n, p, k, r));
        };
        foreach (string line in File.ReadAllLines(custom))
        {
            var a = line.Split('\t');
            if (a.Length >= 2)
                add(a[0], a[1], a.Length > 2 ? a[2] : "", 95);
        }
        string sys = Environment.SystemDirectory;
        foreach (string s in new[] { @"PowerShell|WindowsPowerShell\v1.0\powershell.exe|ps pwsh shell",
                                     "命令提示符|cmd.exe|cmd", "记事本|notepad.exe|np",
                                     "计算器|calc.exe|calc", "任务管理器|taskmgr.exe|task",
                                     "控制面板|control.exe|control", "画图|mspaint.exe|paint",
                                     "注册表编辑器|regedit.exe|regedit", "远程桌面|mstsc.exe|rdp",
                                     "设备管理器|devmgmt.msc|dev", "截图工具|SnippingTool.exe|snip" })
        {
            var a = s.Split('|');
            add(a[0], Path.Combine(sys, a[1]), a[2], a[0] == "PowerShell" ? 80 : 45);
        }
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        add("文件资源管理器", Path.Combine(win, "explorer.exe"), "explorer wj", 65);
        add("注册表编辑器", Path.Combine(win, "regedit.exe"), "regedit", 40);
        list.Add(new Entry("设置", "ms-settings:", "settings", 60));
        foreach (string proc in new[] { "Weixin", "WeChat" })
            foreach (var pr in Process.GetProcessesByName(proc))
                try
                {
                    add("微信", pr.MainModule.FileName, "wx weixin wechat", 90);
                }
                catch
                {
                }
        foreach (var f in roots)
            Scan(Environment.GetFolderPath(f), 7, true, list);
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (string prefix in new[] {
                         @"Software\Microsoft\Windows\CurrentVersion\App Paths",
                         @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths"
                     })
                try
                {
                    using (
                        var key = hive.OpenSubKey(
                            prefix)) if (key !=
                                         null) foreach (string sub in key
                                                            .GetSubKeyNames()) using (var k =
                                                                                          key.OpenSubKey(sub))
                    {
                        string p = Convert.ToString(k.GetValue("")).Trim('"');
                        if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            add(Path.GetFileNameWithoutExtension(sub), p, "", 20);
                    }
                }
                catch
                {
                }
        foreach (string dir in File.ReadAllLines(Path.Combine(data, "folders.txt")))
            Scan(dir.Trim(), 3, false, list);
        Catalog.AddPackaged(list);
        var unique =
            list.Where(e => !Regex.IsMatch(e.name, @"(?i)unins|uninstall|卸载|crash|helper|update(r)?$|" +
                                                   @"setup|installer|^install|^remove|repair|redist|^维护"))
                .OrderByDescending(e => e.rank)
                .GroupBy(e => e.baseName)
                .Select(g => g.First())
                .ToList();
        WindowList.Resolve(unique);
        return unique;
    }
    static void Scan(string dir, int depth, bool shortcuts, List<Entry> list)
    {
        if (depth < 0 || !Directory.Exists(dir))
            return;
        try
        {
            foreach (string p in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext != ".exe" && ext != ".lnk")
                    continue;
                string n = Path.GetFileNameWithoutExtension(p);
                string alias = "";
                if (n == "微信" || n.ToLower() == "weixin" || n.ToLower() == "wechat")
                    alias = "wx weixin wechat 微信";
                if (n == "Microsoft Edge")
                    alias = "edge msedge";
                if (n.Contains("谷歌浏览器") || n == "Google Chrome")
                    alias = "chrome gg";
                list.Add(new Entry(n, p, alias, alias.StartsWith("wx") ? 85 : shortcuts ? 30 : 5));
            }
            foreach (var d in Directory.GetDirectories(dir))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0 &&
                    !Regex.IsMatch(Path.GetFileName(d),
                                   @"(?i)^(node_modules|resources|locales|plugins|runtime|\.git|uninstall)$"))
                    Scan(d, depth - 1, shortcuts, list);
        }
        catch
        {
        }
    }

    NotifyIcon tray = new NotifyIcon();
    List<Entry> all = new List<Entry>(), hits = new List<Entry>();
    int pos, offset;
    bool busy, paused, capturing, primary, secondary, privateKey;
    string[] excluded = {};
    static bool GameProcess(string name, string[] customGames, Func<string> path)
    {
        if (customGames.Contains(name, StringComparer.OrdinalIgnoreCase))
            return true;
        if (Regex.IsMatch(name,
                          @"^(overwatch|deltaforce(client)?(-win64-shipping)?|cs2|dota2|hoi4|valorant-" +
                          @"win64-shipping|league of legends|tslgame|minecraft\.windows)$",
                          RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return true;
        // A launcher directory alone can also contain desktop utilities.
        if (!name.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase))
            return false;
        return Regex.IsMatch(
            path(),
            @"(?i)\\(steamapps\\common|游戏(?!\\游戏优化\\)|WeGameApps|Riot Games|Epic Games|XboxGames)\\");
    }
    static bool CheckGameProtection()
    {
        var list = new[] { "customgame" };
        Func<string> steam = () => @"C:\Steam\steamapps\common\Demo\Demo.exe";
        return new[] { "Weixin", "WeChat", "msedge", "chrome", "POWERPNT", "vlc", "notepad", "Wallpaper32" }
                   .All(n => !GameProcess(n, list, steam)) &&
               new[] { "Overwatch", "DeltaForceClient-Win64-Shipping", "CS2", "CustomGame" }.All(
                   n => GameProcess(n, list, () => "")) &&
               GameProcess("Demo-Win64-Shipping", list, steam) &&
               !GameProcess("Demo-Win64-Shipping", list, () => @"C:\Tools\Demo.exe");
    }
    bool Protected()
    {
        if (paused || capturing)
            return true;
        IntPtr w = GetForegroundWindow();
        if (w == IntPtr.Zero || w == Handle)
            return false;
        int pid;
        GetWindowThreadProcessId(w, out pid);
        try
        {
            using (var p = Process.GetProcessById(pid)) return GameProcess(p.ProcessName, excluded,
                                                                           () => p.MainModule.FileName);
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
        catch (NotSupportedException)
        {
        }
        return false;
    }
    W.Window panel;
    C.TextBox box;
    C.StackPanel rows;
    C.Grid surface;
    C.Border glass;
    double dpi, scale;
    string sizeFile = Path.Combine(data, "size.txt");
    int sizeMode = 1;
    void SetSize(int mode)
    {
        sizeMode = mode;
        File.WriteAllText(sizeFile, mode.ToString());
        Place();
    }
    IntPtr hwnd;
    static Point Clamp(Point pt, Rectangle b, int width, int height)
    {
        return new Point(Math.Max(b.Left, Math.Min(pt.X, b.Right - width)),
                         Math.Max(b.Top, Math.Min(pt.Y, b.Bottom - height)));
    }
    // Transparent room around the glass body for the two shadow layers.
    // Keep in sync with the Surface margin in Panel.xaml.
    const double ShadowPadLeft = 24, ShadowPadTop = 24, ShadowPadRight = 24, ShadowPadBottom = 30;
    // Keep these two in sync with Header Height and the nominal body height
    // used for centring in Panel.xaml.
    const double HeaderHeight = 84, NominalBodyHeight = 220;
    // Collapsed search bar uses a full capsule; expanded results use a smaller
    // rounded panel. Both the SDF and the hit test read this field.
    double cornerRadiusDip = 20;
    bool lightAppearance, themeKnown;
    internal bool LightTheme { get { return lightAppearance; } }
    static int tintR = 255, tintG = 255, tintB = 255;
    bool shapeAnimating, shapeCollapsing, themeRenderPending;
    readonly Stopwatch shapeClock = new Stopwatch();
    double shapeFromRadius, shapeToRadius, shapeFromHeight, shapeToHeight;
    const double ShapeAnimMs = 300;
    bool resultsExpanded;
    double backdropCompensation = 1.0;
    Point BodyOriginPx()
    {
        return new Point((int)Math.Round((double)(panel.Left * dpi + ShadowPadLeft * dpi)),
                         (int)Math.Round((double)(panel.Top * dpi + ShadowPadTop * dpi)));
    }
    int BodyWidthPx()
    {
        return (int)Math.Round(panel.ActualWidth * dpi - (ShadowPadLeft + ShadowPadRight) * dpi);
    }
    int BodyHeightPx()
    {
        return (int)Math.Round(panel.ActualHeight * dpi - (ShadowPadTop + ShadowPadBottom) * dpi);
    }
    partial void ConstrainProbePosition(ref Point body);
    void Place()
    {
        Point p = Cursor.Position;
        var b = Screen.FromPoint(p).WorkingArea;
        double padWidth = (ShadowPadLeft + ShadowPadRight) * dpi;
        double padHeight = (ShadowPadTop + ShadowPadBottom) * dpi;
        scale = Math.Min(new[] { 0.92, 1.08, 1.25 }[sizeMode],
                         Math.Min((b.Width - padWidth - 8) / surface.Width,
                                  (b.Height - padHeight - 8) / NominalBodyHeight));
        if (scale < 0.2)
            scale = 0.2;
        surface.LayoutTransform = new M.ScaleTransform(scale / dpi, scale / dpi);
        int width = (int)Math.Ceiling(surface.Width * scale),
            height = (int)Math.Ceiling(NominalBodyHeight * scale);
        p = new Point(b.Left + (b.Width - width) / 2, b.Top + (b.Height - height) / 3);
        p = Clamp(p, b, width, height);
        ConstrainProbePosition(ref p);
        panel.Left = (p.X - ShadowPadLeft * dpi) / dpi;
        panel.Top = (p.Y - ShadowPadTop * dpi) / dpi;
    }
    [DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint milliseconds);
    [DllImport("winmm.dll")]
    static extern uint timeEndPeriod(uint milliseconds);
    bool panelDragging, dragClockActive;
    Point dragOffset, latestPointer;
    void BeginPanelDrag(Point pointer)
    {
        var origin = BodyOriginPx();
        dragOffset = new Point(pointer.X - origin.X, pointer.Y - origin.Y);
        latestPointer = pointer;
        if (!panel.CaptureMouse())
            return;
        panelDragging = true;
        SetClickThrough(false);
        dragClockActive = timeBeginPeriod(1) == 0;
        M.CompositionTarget.Rendering += RenderPanelDrag;
    }
    int lastDragSample;
    void RenderPanelDrag(object sender, EventArgs e)
    {
        var previousLeft = panel.Left;
        var previousTop = panel.Top;
        MoveToPointer();
        int now = Environment.TickCount;
        if (panel.Left == previousLeft && panel.Top == previousTop &&
            unchecked((uint)(now - lastDragSample)) < 75)
            return;
        lastDragSample = now;
        RefreshBackdrop();
    }
    void MoveToPointer()
    {
        var target = new Point(latestPointer.X - dragOffset.X, latestPointer.Y - dragOffset.Y);
        target = Clamp(target, Screen.FromPoint(latestPointer).WorkingArea,
                       Math.Max(1, BodyWidthPx()), Math.Max(1, BodyHeightPx()));
        double left = (target.X - ShadowPadLeft * dpi) / dpi;
        double top = (target.Y - ShadowPadTop * dpi) / dpi;
        if (panel.Left != left)
            panel.Left = left;
        if (panel.Top != top)
            panel.Top = top;
    }
    void EndPanelDrag()
    {
        if (!panelDragging)
            return;
        panelDragging = false;
        if (dragClockActive)
        {
            timeEndPeriod(1);
            dragClockActive = false;
        }
        M.CompositionTarget.Rendering -= RenderPanelDrag;
        if (panel.IsMouseCaptured)
            panel.ReleaseMouseCapture();
        UpdateClickThrough();
    }
    void SetClickThrough(bool through)
    {
        if (hwnd == IntPtr.Zero)
            return;
        int style = GetWindowLong(hwnd, -20);
        int next = through ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
        if (next != style)
            SetWindowLong(hwnd, -20, next);
    }
    bool CursorInsideBody()
    {
        var p = Cursor.Position;
        int bw = BodyWidthPx(), bh = BodyHeightPx();
        double rs = reveal.ScaleX, ry = reveal.ScaleY;
        double left = panel.Left * dpi + ShadowPadLeft * dpi + (bw - bw * rs) / 2;
        double top = panel.Top * dpi + ShadowPadTop * dpi + (bh - bh * ry) / 2;
        return InRoundedRect(p.X, p.Y, left, top, bw * rs, bh * ry, cornerRadiusDip * scale * rs);
    }
    void UpdateClickThrough()
    {
        if (!clickThroughEnabled)
        {
            SetClickThrough(false);
            return;
        }
        if (!panelWanted || !panel.IsVisible)
        {
            SetClickThrough(false);
            return;
        }
        // A layered window still intercepts pixels whose alpha is nonzero,
        // which includes the soft shadow in the transparent margin. Make the
        // whole window transparent to the mouse only while the pointer is
        // outside the visible glass body; the body itself stays clickable.
        if (panelDragging)
        {
            SetClickThrough(false);
            return;
        }
        SetClickThrough(!CursorInsideBody());
    }
    void Drag(object sender, I.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != I.MouseButton.Left || (box.IsMouseOver && box.Text.Length > 0) ||
            ((C.Border)panel.FindName("Escape")).IsMouseOver)
            return;
        if (e.ClickCount == 2)
        {
            ResetPosition();
            return;
        }
        e.Handled = true;
        BeginPanelDrag(Cursor.Position);
    }
    void ResetPosition()
    {
        Place();
    }
    bool waitingForDrop;
    static bool PhotoPath(string p)
    {
        return Regex.IsMatch(p, @"(?i)\.(png|jpe?g|bmp|gif|tiff?)$") && File.Exists(p);
    }
    static Bitmap ReadPhoto(string p)
    {
        using (var source = Image.FromFile(p))
        {
            if ((long)source.Width * source.Height > 36000000)
                throw new InvalidOperationException("图片超过 3600 万像素");
            return new Bitmap(source);
        }
    }
    void Edit(Bitmap b, Point? origin = null, bool privacy = false)
    {
        HidePanel();
        var editor = new Editor(b, origin, privacy);
        editor.Show();
        editor.Activate();
    }
    bool Import(string[] files)
    {
        string path = files.FirstOrDefault(PhotoPath);
        if (path == null)
            return false;
        Edit(ReadPhoto(path));
        return true;
    }
    bool PasteImage()
    {
        try
        {
            if (Clipboard.ContainsFileDropList() &&
                Import(Clipboard.GetFileDropList().Cast<string>().ToArray()))
                return true;
            if (Clipboard.ContainsImage())
                using (var source = Clipboard.GetImage())
                {
                    if (source != null)
                    {
                        Edit(new Bitmap(source));
                        return true;
                    }
                }
        }
        catch (Exception ex)
        {
            Tip(ex.Message);
            return true;
        }
        return false;
    }
    int showId, openedAt;
    // Logical visibility is separate from Window.IsVisible. A hide first
    // renders one fully transparent frame so the layered window does not keep
    // the previous panel as its cached surface; only then is the HWND hidden.
    bool panelWanted, hidePending;
    bool clickThroughEnabled = true;
    readonly W.Threading.DispatcherTimer hideTimer = new W.Threading.DispatcherTimer();
    readonly W.Threading.DispatcherTimer clickTimer = new W.Threading.DispatcherTimer();
    const int WS_EX_TRANSPARENT = 0x20;
    [DllImport("user32")]
    static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32")]
    static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32")]
    static extern IntPtr SetFocus(IntPtr window);
    void FocusQuery()
    {
        if (!panelWanted || !panel.IsVisible || (!panel.IsActive && GetForegroundWindow() != hwnd))
            return;
        if (!box.IsKeyboardFocused)
        {
            if (GetForegroundWindow() == hwnd)
                SetFocus(hwnd);
            I.FocusManager.SetFocusedElement(panel, box);
            I.Keyboard.Focus(box);
        }
    }
    int? emptyDeleteAt;
    bool DoubleDelete(I.Key key, bool repeat, int now)
    {
        if (key != I.Key.Back && key != I.Key.Delete || box.Text.Length != 0 ||
            I.Keyboard.Modifiers != I.ModifierKeys.None)
        {
            emptyDeleteAt = null;
            return false;
        }
        if (repeat)
            return false;
        bool twice = emptyDeleteAt.HasValue && unchecked((uint)(now - emptyDeleteAt.Value)) <= 550;
        emptyDeleteAt = twice ? (int ?) null: now;
        return twice;
    }
    // Hook only while the launcher owns focus. Post navigation to keep the hook short.
    const int WheelMessage = 0x8000 + 41;
    delegate IntPtr MouseProc(int code, IntPtr message, IntPtr info);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr SetWindowsHookEx(int kind, MouseProc callback, IntPtr module, uint thread);
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr info);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool PostMessage(IntPtr window, int msg, IntPtr w, IntPtr l);
    MouseProc wheelProc;
    IntPtr wheelHook;
    int wheelSession;
    bool explicitSelection, needsReselect;
    string resultQuery;
    void StartWheel()
    {
        if (wheelHook != IntPtr.Zero)
            return;
        wheelProc = OnMouse;
        wheelHook = SetWindowsHookEx(14, wheelProc, GetModuleHandle(null), 0);
    }
    void StopWheel()
    {
        explicitSelection = false;
        wheelSession++;
        if (wheelHook != IntPtr.Zero && UnhookWindowsHookEx(wheelHook))
            wheelHook = IntPtr.Zero;
    }
    IntPtr OnMouse(int code, IntPtr message, IntPtr info)
    {
        if (code == 0)
            UpdateClickThrough();
        if (code == 0 && (message == (IntPtr)0x201 || message == (IntPtr)0x204 || message == (IntPtr)0x207))
            manualLeave =
                WindowFromPoint(new Point(Marshal.ReadInt32(info), Marshal.ReadInt32(info, 4))) != hwnd;
        if (code == 0 && message == (IntPtr)0x20A && !composing && GetForegroundWindow() == hwnd && !waitingForDrop)
        {
            int delta = Marshal.ReadInt16(info, 10); // MSLLHOOKSTRUCT.mouseData high word
            if (delta != 0 &&
                PostMessage(hwnd, WheelMessage, (IntPtr)(-Math.Sign(delta)), (IntPtr)wheelSession))
                return (IntPtr)1;
        }
        return CallNextHookEx(wheelHook, code, message, info);
    }
    bool SpaceOpens()
    {
        return !needsReselect && explicitSelection && hits.Count > 0 && pos >= 0 && pos < hits.Count && !waitingForDrop;
    }
    void ShowQuery(int hotkey = 0)
    {
        BeginQueryInput(hotkey);
        emptyDeleteAt = null;
        if (hidePending)
        {
            hideTimer.Stop();
            hidePending = false;
            panel.Opacity = 1;
        }
        panelWanted = true;
        int id = ++showId;
        IntPtr previousForeground = GetForegroundWindow();
        openedAt = Environment.TickCount;
        I.FocusManager.SetFocusedElement(panel, box);
        panel.Show();
        if (GetForegroundWindow() != hwnd)
        {
            SetForegroundWindow(hwnd);
            panel.Activate();
        }
        FocusQuery();
        panel.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Input,
                                     new Action(() =>
                                                {
                                                    if (showId != id || !panelWanted || regain.Enabled || Leaving())
                                                        return;
                                                    // Retry once if Windows still reports the same foreground
                                                    // window as at hotkey entry.
                                                    if (previousForeground != IntPtr.Zero &&
                                                        previousForeground != hwnd &&
                                                        GetForegroundWindow() == previousForeground)
                                                        SetForegroundWindow(hwnd);
                                                    FocusQuery();
                                                }));
    }
    bool toggleAltPending;
    IntPtr PanelMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        // RegisterHotKey takes Space out of the normal key stream. Windows
        // can then interpret Alt-up as a standalone menu activation. The
        // layered HWND still receives it during the transparent hide frame.
        if (toggleAltPending)
        {
            if (msg == 0x112 && (wp.ToInt64() & 0xfff0) == 0xf100 && lp == IntPtr.Zero)
            {
                toggleAltPending = false;
                handled = true;
                return IntPtr.Zero;
            }
            // A new shortcut (including F10) must keep its own menu semantics.
            if ((msg == 0x100 || msg == 0x104) && wp.ToInt32() != 32)
                toggleAltPending = false;
        }
        if (msg == 0x84) // WM_NCHITTEST
        {
            if (!panelWanted || !panel.IsVisible)
                return IntPtr.Zero;
            long value = lp.ToInt64();
            int sx = unchecked((short)(value & 0xFFFF));
            int sy = unchecked((short)((value >> 16) & 0xFFFF));
            int bw = BodyWidthPx(), bh = BodyHeightPx();
            double rs = reveal.ScaleX, ry = reveal.ScaleY;
            double left = panel.Left * dpi + ShadowPadLeft * dpi + (bw - bw * rs) / 2;
            double top = panel.Top * dpi + ShadowPadTop * dpi + (bh - bh * ry) / 2;
            double radius = cornerRadiusDip * scale * rs;
            // The shadow lives in the transparent margin, but its pixels are
            // not alpha-zero, so the layered window would otherwise keep the
            // mouse there. Outside the rounded glass body the hit test is
            // explicitly handed to the window underneath.
            if (!InRoundedRect(sx, sy, left, top, bw * rs, bh * ry, radius))
            {
                handled = true;
                return (IntPtr)(-1); // HTTRANSPARENT
            }
        }
        if (!panelWanted || !panel.IsVisible)
            return IntPtr.Zero;
        // A rapid reopen can reuse the still-visible HWND. The keydown may
        // predate activation, leaving only the translated character to us.
        bool character = msg == 0x102 || msg == 0x106;
        if (!panel.IsActive && !(character && GetForegroundWindow() == hwnd))
            return IntPtr.Zero;
        TrackComposition(msg);
        if (msg == WheelMessage)
        {
            handled = true;
            if (lp == (IntPtr)wheelSession && !waitingForDrop && GetForegroundWindow() == hwnd)
                Navigate(wp.ToInt32());
            return IntPtr.Zero;
        }
        if (msg == 0x100 || msg == 0x104)
        {
            int vk = wp.ToInt32();
            // A held key may start repeating before WPF receives its first
            // keydown on this HWND. Bit 30 reflects the prior physical state.
            bool repeat = (lp.ToInt64() & 0x40000000L) != 0;
            if (!composing && repeat && (vk == 13 || (vk == 32 && (wakeSpace || SpaceOpens()))))
            {
                handled = true;
                return IntPtr.Zero;
            }
            manualLeave = (vk == 9 && msg == 0x104) || vk == 91 || vk == 92;
            FocusQuery();
        }
        if (character && !composing && !regain.Enabled && !manualLeave &&
            ((wakeModifiers & I.ModifierKeys.Alt) != 0 ||
             unchecked((uint)(Environment.TickCount - openedAt)) < 500))
        {
            char c = (char)wp.ToInt32();
            if (char.IsLetterOrDigit(c) && (I.Keyboard.Modifiers & I.ModifierKeys.Control) == 0)
            {
                if (!box.IsKeyboardFocused)
                    FocusQuery();
                if (msg == 0x106 && box.IsKeyboardFocused)
                {
                    // Process a residual Alt letter once through normal WPF
                    // text input, without the WM_SYSCHAR Alt context bit.
                    handled = true;
                    SendMessage(hwnd, 0x102, wp, (IntPtr)(lp.ToInt64() & ~0x20000000L));
                }
            }
        }
        return IntPtr.Zero;
    }
    static bool InRoundedRect(double x, double y, double left, double top, double width, double height,
                              double radius)
    {
        if (x < left || y < top || x >= left + width || y >= top + height)
            return false;
        radius = Math.Min(radius, Math.Min(width, height) / 2);
        double dx = 0, dy = 0;
        if (x < left + radius)
            dx = left + radius - x;
        else if (x > left + width - radius)
            dx = x - (left + width - radius);
        if (y < top + radius)
            dy = top + radius - y;
        else if (y > top + height - radius)
            dy = y - (top + height - radius);
        return dx * dx + dy * dy <= radius * radius;
    }
    void Toggle(int hotkey = 0)
    {
        toggleAltPending = (hotkey & 1) != 0;
        if (panelWanted && !regain.Enabled)
        {
            HidePanel();
            return;
        }
        if (Protected())
            return;
        manualLeave = false;
        recoveries = 0;
        bool returning = (resume || regain.Enabled) && Fresh(Environment.TickCount, lostAt);
        regain.Stop();
        resume = false;
        if (!returning)
        {
            view = 0;
            waitingForDrop = false;
            if (box.Text.Length > 0)
                box.Clear();
            else
                Search();
        }
        Place();
        Stamp("place");
        PrepareAppearance();
        ShowQuery(hotkey);
        if (returning)
            RestoreQueryPosition();
        Stamp("focus");
        StartAppearance();
    }
    void UpdateRevealOrigin()
    {
        if (surface == null || surface.ActualHeight <= 0)
            return;
        // Keep the search row still while the candidate area grows: the
        // reveal pulses around the centre of the 78-DIP header instead of the
        // centre of the changing surface.
        surface.RenderTransformOrigin =
            new W.Point(0.5, Math.Min(0.5, (1.3 + HeaderHeight / 2) / surface.ActualHeight));
        if (shadowLayer != null && shadowLayer.Width > 0 && shadowLayer.Height > 0 && dpi > 0)
        {
            // The shadow image lives at window level so its fringe is not
            // clipped by Surface. Share the reveal transform and place its
            // scale centre at the same physical point as Surface's origin.
            double originY = Math.Min(0.5, (1.3 + HeaderHeight / 2) / surface.ActualHeight);
            shadowLayer.RenderTransformOrigin =
                new W.Point((ShadowPadLeft * dpi + surface.Width * scale * .5) / (shadowLayer.Width * dpi),
                            (ShadowPadTop * dpi + surface.ActualHeight * scale * originY) / (shadowLayer.Height * dpi));
        }
    }
    void HidePanel()
    {
        if (!panelWanted && !panel.IsVisible)
            return;
        panelWanted = false;
        showId++;
        regain.Stop();
        miss.Stop();
        StopWheel();
        clickTimer.Stop();
        SetClickThrough(false);
        StopLiveGlass();
        reveal.BeginAnimation(M.ScaleTransform.ScaleXProperty, null);
        reveal.BeginAnimation(M.ScaleTransform.ScaleYProperty, null);
        var edge = panel.FindName("EdgeGlow") as C.Border;
        if (edge != null)
        {
            edge.BeginAnimation(W.UIElement.OpacityProperty, null);
            edge.Opacity = 0;
        }
        if (!panel.IsVisible)
        {
            hideTimer.Stop();
            hidePending = false;
            panel.Opacity = 1;
            return;
        }
        panel.Opacity = 0;
        hidePending = true;
        hideTimer.Stop();
        hideTimer.Start();
    }
    void FinishHide()
    {
        hideTimer.Stop();
        if (!hidePending || panelWanted)
            return;
        hidePending = false;
        if (panel.IsVisible)
            panel.Hide();
        panel.Opacity = 1;
    }
    void HidePanelAndWait()
    {
        HidePanel();
        if (!panel.IsVisible)
            return;
        var loop = new W.Threading.DispatcherFrame();
        var poll = new W.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5) };
        var clock = Stopwatch.StartNew();
        poll.Tick += (s, e) =>
        {
            if (!panel.IsVisible || clock.ElapsedMilliseconds > 300)
            {
                poll.Stop();
                loop.Continue = false;
            }
        };
        poll.Start();
        try
        {
            W.Threading.Dispatcher.PushFrame(loop);
        }
        finally
        {
            poll.Stop();
        }
        if (panel.IsVisible)
        {
            hideTimer.Stop();
            hidePending = false;
            panel.Opacity = 1;
            panel.Hide();
        }
    }
    void InitPanel()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml")) panel =
            (W.Window)W.Markup.XamlReader.Load(stream);
        surface = (C.Grid)panel.FindName("Surface");
        glass = (C.Border)panel.FindName("Glass");
        box = (C.TextBox)panel.FindName("Query");
        rows = (C.StackPanel)panel.FindName("Rows");
        hwnd = new W.Interop.WindowInteropHelper(panel).EnsureHandle();
        W.Interop.HwndSource.FromHwnd(hwnd).AddHook(PanelMessage);
        regain.Tick += (s, e) => TryRegain();
        panel.Activated += (s, e) =>
        {
            if (!panelWanted)
                return;
            if (regain.Enabled)
                RestoreQueryPosition();
            manualLeave = false;
            StartWheel();
            FocusQuery();
        };
        panel.PreviewKeyUp += (s, e) =>
        {
            ReleaseWakeKey(e.Key == I.Key.System ? e.SystemKey : e.Key);
            if (e.Key == I.Key.LeftAlt || e.Key == I.Key.RightAlt || e.SystemKey == I.Key.LeftAlt ||
                e.SystemKey == I.Key.RightAlt)
                FocusQuery();
        };
        dpi = W.Interop.HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11;
        hideTimer.Interval = TimeSpan.FromMilliseconds(40);
        hideTimer.Tick += (s, e) => FinishHide();
        clickTimer.Interval = TimeSpan.FromMilliseconds(16);
        clickTimer.Tick += (s, e) => UpdateClickThrough();
        int mode;
        if (File.Exists(sizeFile) && int.TryParse(File.ReadAllText(sizeFile), out mode) && mode >= 0 &&
            mode < 3)
            sizeMode = mode;
        panel.SizeChanged += (s, e) =>
        {
            if (!panelWanted || !panel.IsVisible || panel.Left < SystemInformation.VirtualScreen.Left - 1000)
                return;
            UpdateRevealOrigin();
            UpdateRimLight();
            UpdateLensLayoutForCurrentSize();
            double padWidth = (ShadowPadLeft + ShadowPadRight) * dpi;
            double padHeight = (ShadowPadTop + ShadowPadBottom) * dpi;
            var body = new Point((int)Math.Round(panel.Left * dpi + ShadowPadLeft * dpi),
                                 (int)Math.Round(panel.Top * dpi + ShadowPadTop * dpi));
            var point = Clamp(body, Screen.FromHandle(hwnd).WorkingArea,
                              (int)Math.Ceiling(e.NewSize.Width * dpi - padWidth),
                              (int)Math.Ceiling(e.NewSize.Height * dpi - padHeight));
            double left = (point.X - ShadowPadLeft * dpi) / dpi;
            double top = (point.Y - ShadowPadTop * dpi) / dpi;
            if (Math.Abs(panel.Left - left) > .001)
                panel.Left = left;
            if (Math.Abs(panel.Top - top) > .001)
                panel.Top = top;
        };
        InitLiveGlass();
        panel.IsVisibleChanged += (s, e) =>
        {
            panelWanted = panel.IsVisible;
            if (!panel.IsVisible)
            {
                clickTimer.Stop();
                SetClickThrough(false);
                regain.Stop();
                miss.Stop();
                StopWheel();
                StopLiveGlass();
            }
        };
        panel.Deactivated += (s, e) => LostPanel();
        panel.Closing += (s, e) =>
        {
            e.Cancel = true;
            HidePanel();
        };
        ((C.Grid)panel.FindName("Header")).PreviewMouseLeftButtonDown += Drag;
        panel.PreviewMouseMove += (s, e) =>
        {
            if (panelDragging)
                latestPointer = Cursor.Position;
        };
        panel.PreviewMouseLeftButtonUp += (s, e) =>
        {
            if (!panelDragging)
                return;
            latestPointer = Cursor.Position;
            MoveToPointer();
            EndPanelDrag();
            RefreshBackdrop();
            box.Focus();
            e.Handled = true;
        };
        panel.LostMouseCapture += (s, e) =>
        {
            if (!panel.IsMouseCaptured)
                EndPanelDrag();
        };

        ((C.Border)panel.FindName("Escape")).MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            HidePanel();
        };
        panel.PreviewMouseWheel += (s, e) =>
        {
            if (!panel.IsActive || waitingForDrop || composing)
                return;
            Navigate(-Math.Sign(e.Delta));
            e.Handled = true;
        };
        InitQueryInput();
        box.TextChanged += (s, e) =>
        {
            if (box.Text.Length != 0)
                waitingForDrop = false;
            view = 0;
            emptyDeleteAt = null;
            Search();
            YieldShapeToCaret();
            QueryChanged();
        };
        panel.PreviewDragOver += (s, e) =>
        {
            e.Effects =
                (e.Data.GetDataPresent(W.DataFormats.FileDrop) || e.Data.GetDataPresent(W.DataFormats.Bitmap))
                    ? W.DragDropEffects.Copy
                    : W.DragDropEffects.None;
            e.Handled = true;
        };
        panel.PreviewDrop += (s, e) =>
        {
            e.Handled = true;
            try
            {
                if (e.Data.GetDataPresent(W.DataFormats.FileDrop))
                {
                    var files = (string[])e.Data.GetData(W.DataFormats.FileDrop);
                    if (!Import(files))
                        AddFiles(files);
                }
                else if (e.Data.GetDataPresent(W.DataFormats.Bitmap))
                {
                    var source = e.Data.GetData(W.DataFormats.Bitmap) as M.Imaging.BitmapSource;
                    if (source == null)
                    {
                        e.Effects = W.DragDropEffects.None;
                        return;
                    }
                    var enc = new M.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(M.Imaging.BitmapFrame.Create(source));
                    using (var stream = new MemoryStream())
                    {
                        enc.Save(stream);
                        stream.Position = 0;
                        using (var img = new Bitmap(stream)) Edit(new Bitmap(img));
                    }
                }
                else
                {
                    e.Effects = W.DragDropEffects.None;
                    return;
                }
                e.Effects = W.DragDropEffects.Copy;
            }
            catch (Exception ex)
            {
                Tip(ex.Message);
                e.Effects = W.DragDropEffects.None;
            }
        };
        Place();
    }
    static M.Brush Tint(byte a)
    {
        var b = new M.SolidColorBrush(M.Color.FromArgb(a, (byte)tintR, (byte)tintG, (byte)tintB));
        b.Freeze();
        return b;
    }
    static M.Brush Solid(byte a, byte r, byte g, byte b)
    {
        var brush = new M.SolidColorBrush(M.Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
    void SetCornerRadius(string name, double radius)
    {
        var border = panel.FindName(name) as C.Border;
        if (border != null)
            border.CornerRadius = new W.CornerRadius(radius);
    }
    double CollapsedRadius()
    {
        return 1.3 + HeaderHeight / 2.0;
    }
    void ApplyVisualCornerRadius(double radius)
    {
        if (panel != null && Math.Abs(radius - cornerRadiusDip) < .001)
            return;
        cornerRadiusDip = radius;
        SetCornerRadius("AmbientGlow", radius);
        SetCornerRadius("ShadowFar", radius);
        SetCornerRadius("ShadowNear", radius);
        SetCornerRadius("Glass", radius);
        SetCornerRadius("Cover", Math.Max(0, radius - .8));
        SetCornerRadius("DepthShade", Math.Max(0, radius - .6));
        SetCornerRadius("EdgeGlow", radius);
    }
    void UpdateCornerRadius()
    {
        if (panel == null || shapeAnimating)
            return;
        double target = CollapsedRadius();
        if (Math.Abs(target - cornerRadiusDip) < .01)
            return;
        ApplyVisualCornerRadius(target);
    }
    double CurrentResultsHeight(C.StackPanel results)
    {
        if (results == null || results.Visibility != W.Visibility.Visible)
            return 0;
        if (!double.IsNaN(results.Height))
            return results.Height;
        return double.IsNaN(results.ActualHeight) ? 0 : results.ActualHeight;
    }
    void BeginShapeAnimation(double toRadius, double toHeight, bool collapse)
    {
        var results = panel.FindName("Results") as C.StackPanel;
        shapeCollapsing = collapse;
        shapeFromRadius = cornerRadiusDip;
        shapeFromHeight = CurrentResultsHeight(results);
        shapeToRadius = toRadius;
        shapeToHeight = toHeight;
        shapeAnimating = true;
        themeRenderPending = false;
        if (results != null)
        {
            results.Visibility = W.Visibility.Visible;
            results.Height = shapeFromHeight;
        }
        shapeClock.Restart();
        M.CompositionTarget.Rendering += ShapeFrame;
    }
    W.Threading.DispatcherOperation pendingShape;
    void YieldShapeToCaret()
    {
        if (!shapeAnimating || pendingShape != null)
            return;
        // WPF schedules the caret adorner after layout. Resizing every render
        // can starve that work even when CaretIndex is already correct. Let
        // text settle on every edit, including reversals, without a sleep or
        // changing the spring clock.
        M.CompositionTarget.Rendering -= ShapeFrame;
        pendingShape = panel.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.ContextIdle,
            new Action(() =>
            {
                pendingShape = null;
                if (shapeAnimating && panelWanted)
                    M.CompositionTarget.Rendering += ShapeFrame;
            }));
    }
    void ShapeFrame(object sender, EventArgs e)
    {
        if (!shapeAnimating)
            return;
        double t = Math.Min(1, shapeClock.Elapsed.TotalMilliseconds / ShapeAnimMs);
        // A gentle spring-like ease with about 2% overshoot at the top.
        const double overshoot = .9;
        double k = 1 + (overshoot + 1) * Math.Pow(t - 1, 3) +
                    overshoot * Math.Pow(t - 1, 2);
        ApplyVisualCornerRadius(shapeFromRadius + (shapeToRadius - shapeFromRadius) * k);
        var results = panel.FindName("Results") as C.StackPanel;
        if (results != null)
            results.Height = Math.Max(0, shapeFromHeight + (shapeToHeight - shapeFromHeight) * k);
        if (t >= 1)
            FinishShapeAnimation();
    }
    void FinishShapeAnimation()
    {
        if (!shapeAnimating)
            return;
        shapeAnimating = false;
        M.CompositionTarget.Rendering -= ShapeFrame;
        var results = panel.FindName("Results") as C.StackPanel;
        ApplyVisualCornerRadius(shapeToRadius);
        if (shapeCollapsing)
        {
            if (results != null)
            {
                results.Visibility = W.Visibility.Collapsed;
                results.Height = 0;
            }
            rows.Children.Clear();
        }
        else if (results != null)
            results.Height = shapeToHeight;
        var lensesCanvas = panel.FindName("Lenses") as C.Canvas;
        if (lensesCanvas != null)
            lensesCanvas.Opacity = 1;
        var rimCanvas = panel.FindName("RimLight") as C.Canvas;
        if (rimCanvas != null)
            rimCanvas.Opacity = lightAppearance ? .6 : 1;
        if (panelWanted && panel.IsVisible)
            panel.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                if (!panelWanted || !panel.IsVisible || shapeAnimating)
                    return;
                if (themeRenderPending)
                {
                    themeRenderPending = false;
                    Render();
                }
                UpdateRimLight();
                RefreshBackdrop();
            }));
    }
    void CancelShapeAnimation()
    {
        if (pendingShape != null)
        {
            pendingShape.Abort();
            pendingShape = null;
        }
        if (!shapeAnimating)
            return;
        shapeAnimating = false;
        M.CompositionTarget.Rendering -= ShapeFrame;
        var lensesCanvas = panel.FindName("Lenses") as C.Canvas;
        if (lensesCanvas != null)
            lensesCanvas.Opacity = 1;
        var rimCanvas = panel.FindName("RimLight") as C.Canvas;
        if (rimCanvas != null)
            rimCanvas.Opacity = lightAppearance ? .6 : 1;
    }
    void CompleteResultsLayout(C.StackPanel resultsPanel, bool wasVisible)
    {
        double previousHeight = resultsPanel.Height;
        resultsPanel.Height = double.NaN;
        resultsPanel.Measure(new W.Size(Math.Max(1, surface.Width - 2.6), double.PositiveInfinity));
        double targetHeight = resultsPanel.DesiredSize.Height;
        resultsPanel.Height = previousHeight;
        double currentHeight = CurrentResultsHeight(resultsPanel);
        if (!panelWanted || !panel.IsVisible)
        {
            resultsPanel.Height = targetHeight;
            ApplyVisualCornerRadius(CollapsedRadius());
            return;
        }
        if (shapeAnimating)
        {
            if (shapeCollapsing)
            {
                shapeCollapsing = false;
                shapeFromRadius = cornerRadiusDip;
                shapeFromHeight = currentHeight;
                shapeToRadius = CollapsedRadius();
                shapeToHeight = targetHeight;
                shapeClock.Restart();
            }
            else
            {
                shapeToRadius = CollapsedRadius();
                shapeToHeight = targetHeight;
            }
            return;
        }
        if (!wasVisible || Math.Abs(cornerRadiusDip - CollapsedRadius()) > .01)
        {
            if (!wasVisible)
                PrepareRowReveal();
            BeginShapeAnimation(CollapsedRadius(), targetHeight, false);
        }
        else
        {
            resultsPanel.Height = targetHeight;
            ApplyVisualCornerRadius(CollapsedRadius());
        }
    }
    void UpdateBackdropCompensation()
    {
        backdropCompensation = resultsExpanded ? (lightAppearance ? 1.06 : 1.02) : 1.0;
    }
    void PrepareRowReveal()
    {
        for (int i = 0; i < rows.Children.Count; i++)
        {
            var child = rows.Children[i] as W.UIElement;
            if (child == null)
                continue;
            child.Opacity = 0;
            var slide = new M.TranslateTransform(0, 8);
            child.RenderTransform = slide;
            TimeSpan delay = TimeSpan.FromMilliseconds(105 + i * 35);
            var fade = new M.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210))
            {
                BeginTime = delay,
                EasingFunction = new M.Animation.QuadraticEase { EasingMode = M.Animation.EasingMode.EaseOut },
                FillBehavior = M.Animation.FillBehavior.HoldEnd
            };
            child.BeginAnimation(W.UIElement.OpacityProperty, fade);
            var move = new M.Animation.DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(230))
            {
                BeginTime = delay,
                EasingFunction = new M.Animation.QuadraticEase { EasingMode = M.Animation.EasingMode.EaseOut },
                FillBehavior = M.Animation.FillBehavior.HoldEnd
            };
            slide.BeginAnimation(M.TranslateTransform.YProperty, move);
        }
    }
    void SetTextBrush(string name, M.Brush brush)
    {
        var block = panel.FindName(name) as C.TextBlock;
        if (block != null)
            block.Foreground = brush;
    }
    void UpdateThemeFromMedian(double medianLuma)
    {
        bool target = lightAppearance;
        if (!themeKnown)
        {
            target = medianLuma > 85;
            themeKnown = true;
        }
        else if (lightAppearance && medianLuma < 68)
            target = false;
        else if (!lightAppearance && medianLuma > 105)
            target = true;
        if (target != lightAppearance)
            ApplyContentTheme(target);
    }
    void ApplyContentTheme(bool light)
    {
        lightAppearance = light;
        if (light)
        {
            tintR = 32;
            tintG = 36;
            tintB = 45;
            coverAlpha = 0x85;
            coverR = 0xF2;
            coverG = 0xF5;
            coverB = 0xFA;
            SetTextBrush("Hint", Solid(150, 60, 64, 72));
            var query = panel.FindName("Query") as C.TextBox;
            if (query != null)
            {
                var ink = Solid(255, 24, 28, 36);
                query.Foreground = ink;
                query.CaretBrush = ink;
            }
            var magnifier = panel.FindName("Magnifier") as System.Windows.Shapes.Path;
            if (magnifier != null)
                magnifier.Stroke = Solid(190, 45, 52, 64);
            var drag = panel.FindName("DragHandle") as C.Border;
            if (drag != null)
                drag.Background = Solid(55, 30, 34, 42);
            var escape = panel.FindName("Escape") as C.Border;
            if (escape != null)
            {
                escape.Background = Solid(20, 30, 36, 46);
                escape.BorderBrush = Solid(32, 30, 36, 46);
            }
            SetTextBrush("EscapeText", Solid(165, 30, 36, 46));
            var divider = panel.FindName("Divider") as C.Border;
            if (divider != null)
                divider.Background = Solid(22, 30, 36, 46);
            panel.Foreground = Solid(255, 24, 28, 36);
            var rim = panel.FindName("RimLight") as C.Canvas;
            if (rim != null)
                rim.Opacity = .6;
            var depth = panel.FindName("DepthShade") as C.Border;
            if (depth != null)
                depth.Opacity = .5;
        }
        else
        {
            tintR = tintG = tintB = 255;
            coverAlpha = 0x94;
            coverR = 0x16;
            coverG = 0x18;
            coverB = 0x1E;
            SetTextBrush("Hint", Solid(125, 255, 255, 255));
            var query = panel.FindName("Query") as C.TextBox;
            if (query != null)
            {
                var ink = Solid(255, 255, 255, 255);
                query.Foreground = ink;
                query.CaretBrush = ink;
            }
            var magnifier = panel.FindName("Magnifier") as System.Windows.Shapes.Path;
            if (magnifier != null)
                magnifier.Stroke = Solid(192, 255, 255, 255);
            var drag = panel.FindName("DragHandle") as C.Border;
            if (drag != null)
                drag.Background = Solid(38, 255, 255, 255);
            var escape = panel.FindName("Escape") as C.Border;
            if (escape != null)
            {
                escape.Background = Solid(12, 255, 255, 255);
                escape.BorderBrush = Solid(20, 255, 255, 255);
            }
            SetTextBrush("EscapeText", Solid(168, 255, 255, 255));
            var divider = panel.FindName("Divider") as C.Border;
            if (divider != null)
                divider.Background = Solid(20, 255, 255, 255);
            panel.Foreground = Solid(255, 246, 247, 250);
            var rim = panel.FindName("RimLight") as C.Canvas;
            if (rim != null)
                rim.Opacity = 1;
            var depth = panel.FindName("DepthShade") as C.Border;
            if (depth != null)
                depth.Opacity = 1;
        }
        var cover = panel.FindName("Cover") as C.Border;
        if (cover != null)
            cover.Background = new M.SolidColorBrush(
                M.Color.FromArgb((byte)coverAlpha, (byte)coverR, (byte)coverG, (byte)coverB));
        UpdateBackdropCompensation();
        if (panel.IsVisible)
        {
            if (shapeAnimating)
                themeRenderPending = true;
            else
                Render();
        }
    }
    static C.TextBlock Caption(string text, int size, byte alpha)
    {
        return new C.TextBlock { Text = text, FontSize = size, Foreground = Tint(alpha),
                                 TextTrimming = W.TextTrimming.CharacterEllipsis,
                                 VerticalAlignment = W.VerticalAlignment.Center };
    }
    void Render()
    {
        var resultsPanel = (C.StackPanel)panel.FindName("Results");
        bool wasVisible = resultsPanel.Visibility == W.Visibility.Visible;
        ((C.TextBlock)panel.FindName("Hint")).Visibility =
            box.Text.Length == 0 ? W.Visibility.Visible : W.Visibility.Hidden;
        ((C.TextBlock)panel.FindName("Hint")).Text = view < 0         ? "正在运行"
                                                     : view > 0       ? "最近使用"
                                                     : waitingForDrop ? "拖入图片编辑   ·   Esc 退出"
                                                                      : "搜索应用";
        var notice = (C.TextBlock)panel.FindName("SelectionNotice");
        notice.Visibility = needsReselect ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (needsReselect)
            notice.Text = hits.Count == 0 ? "原结果已失效，请修改搜索" : "原结果已失效，按 Tab 重新选择";
        bool empty = view == 0 && string.IsNullOrWhiteSpace(box.Text);
        resultsExpanded = !empty;
        UpdateBackdropCompensation();
        if (empty)
        {
            if (panelWanted && panel.IsVisible && wasVisible && !shapeAnimating)
                BeginShapeAnimation(CollapsedRadius(), 0, true);
            else if (shapeAnimating && !shapeCollapsing)
            {
                shapeCollapsing = true;
                shapeFromRadius = cornerRadiusDip;
                shapeFromHeight = CurrentResultsHeight(resultsPanel);
                shapeToRadius = CollapsedRadius();
                shapeToHeight = 0;
                shapeClock.Restart();
            }
            else if (!shapeAnimating)
            {
                rows.Children.Clear();
                resultsPanel.Visibility = W.Visibility.Collapsed;
                resultsPanel.Height = 0;
                ApplyVisualCornerRadius(CollapsedRadius());
            }
            return;
        }
        rows.Children.Clear();
        resultsPanel.Visibility = W.Visibility.Visible;
        if (hits.Count == 0)
        {
            var hint = Caption(busy       ? "正在索引应用…"
                               : view > 0 ? "通过 Shade 打开的应用会显示在这里"
                               : view < 0 ? "暂无可切换的窗口"
                                          : "未找到应用，可拖入 EXE 或快捷方式",
                               18, 180);
            hint.Margin = new W.Thickness(22, 22, 0, 22);
            rows.Children.Add(hint);
        }
        for (int i = offset; i < Math.Min(offset + 6, hits.Count); i++)
        {
            int index = i;
            var a = hits[i];
            bool selected = !needsReselect && i == pos;
            var card = new C.Border { Width = 104,
                                      Height = 104,
                                      ToolTip = a.name + "\n" + a.path,
                                      Margin = new W.Thickness(4, 0, 4, 0),
                                      CornerRadius = new W.CornerRadius(16),
                                      Cursor = I.Cursors.Hand,
                                      BorderThickness = new W.Thickness(1),
                                       BorderBrush = Tint((byte)(selected ? 24 : 0)),
                                       Background = Tint((byte)(selected ? 18 : 0)) };
            var grid = new C.Grid();
            card.Child = grid;
            if (windows.Running(a))
                grid.Children.Add(
                    new C.Border { Width = 15, Height = 3, CornerRadius = new W.CornerRadius(2),
                                   Background = new M.SolidColorBrush(M.Color.FromRgb(146, 211, 255)),
                                   HorizontalAlignment = W.HorizontalAlignment.Center,
                                   VerticalAlignment = W.VerticalAlignment.Bottom,
                                   Margin = new W.Thickness(0, 0, 0, 6) });
            var stack = new C.StackPanel { VerticalAlignment = W.VerticalAlignment.Center };
            var icon = new C.Image { Width = 40, Height = 40, Margin = new W.Thickness(0, 0, 0, 9), Opacity = .92 };
            stack.Children.Add(icon);
            LoadIcon(a, icon);
            var title = Caption(a.name, 14, 228);
            title.HorizontalAlignment = W.HorizontalAlignment.Center;
            title.MaxWidth = 96;
            stack.Children.Add(title);
            grid.Children.Add(stack);
            card.MouseEnter += (s, e) =>
            {
                if (!selected)
                    card.Background = Tint(12);
            };
            I.MouseButton? pressed = null;
            card.MouseDown += (s, e) => pressed = e.ChangedButton;
            card.MouseLeave += (s, e) =>
            {
                pressed = null;
                if (!selected)
                    card.Background = Tint(0);
            };
            card.MouseUp += (s, e) =>
            {
                // A refresh or collapse can detach the pressed card before release.
                bool paired = pressed == e.ChangedButton;
                pressed = null;
                if (!paired || !CurrentCard(card, index, a))
                    return;
                if (e.ChangedButton == I.MouseButton.Left || e.ChangedButton == I.MouseButton.Right)
                {
                    needsReselect = false;
                    pos = index;
                    Launch(false, e.ChangedButton == I.MouseButton.Right,
                           (I.Keyboard.Modifiers & I.ModifierKeys.Shift) != 0);
                }
            };
            rows.Children.Add(card);
        }
        CompleteResultsLayout(resultsPanel, wasVisible);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x218 && m.WParam.ToInt32() == 18)
            Rebind();
        if (m.Msg == 0x312)
        {
            if (m.WParam.ToInt32() == 1)
                Toggle(m.LParam.ToInt32() & 7);
            else if ((m.WParam.ToInt32() == 2 || m.WParam.ToInt32() == 3) && (probe || !Protected()))
                CaptureArea(m.WParam.ToInt32() == 3);
            return;
        }
        base.WndProc(ref m);
    }
    bool probe, shown;
    void CaptureArea(bool privacy = false)
    {
        if (capturing)
            return;
        HidePanelAndWait();
        capturing = true;
        try
        {
            using (var snip = new Snip(probe ? new Bitmap(400, 300) : null, privacy))
            {
                if (probe)
                {
                    snip.Opacity = 0;
                    snip.Shown += (s, e) =>
                    {
                        shown = snip.Visible;
                        snip.BeginInvoke(new Action(snip.Close));
                    };
                }
                snip.ShowDialog();
                if (snip.Result != null)
                    Edit(snip.Result, snip.Origin, privacy);
            }
        }
        catch (Exception ex)
        {
            if (probe)
                throw;
            Tip(ex.Message);
        }
        finally
        {
            capturing = false;
        }
    }
    void Tip(string msg)
    {
        tray.ShowBalloonTip(3500, "Shade", msg, ToolTipIcon.Info);
    }
    readonly Usage usage = new Usage(Path.Combine(data, "usage.tsv"));
    readonly WindowList windows = new WindowList();
    int view;
    void Navigate(int direction, bool repeat = false)
    {
        if (composing)
            return;
        if (needsReselect && hits.Count > 0)
        {
            MoveBy(0);
            return;
        }
        if (box.Text.Length != 0)
        {
            MoveBy(direction);
            return;
        }
        if (direction == 0)
            return;
        if (view != 0 && direction == -view && pos > 0)
        {
            MoveBy(-1);
            return;
        }
        if (view == direction)
        {
            if (pos + 1 >= hits.Count)
            {
                if (repeat)
                    return;
                explicitSelection = hits.Count > 0;
                pos = offset = 0;
                Render();
            }
            else
                MoveBy(1);
            return;
        }
        if (repeat && view != 0)
            return;
        windows.Refresh();
        waitingForDrop = false;
        view = direction;
        Search();
        explicitSelection = hits.Count > 0;
    }
    bool CurrentCard(C.Border card, int index, Entry item)
    {
        return panelWanted && card.Parent == rows && index >= 0 && index < hits.Count && hits[index] == item;
    }

    void Search(bool refresh = false)
    {
        // Compute the complete selection before rendering. A refresh must not
        // briefly highlight a replacement or silently change what Enter opens.
        string query = view == 0 ? Entry.Norm(box.Text) : "";
        bool sameQuery = query.Length != 0 && query == resultQuery;
        resultQuery = query;
        bool preserve = refresh && (panelWanted || explicitSelection || resume || regain.Enabled);
        Entry previous = preserve && !needsReselect && pos >= 0 && pos < hits.Count ? hits[pos] : null;
        var next = view < 0   ? windows.Active(all)
                 : view > 0   ? usage.Recent(all.Concat(windows.Active(all)).ToList())
                              : usage.Results(all, query, previous);
        int index = previous == null ? -1 : next.FindIndex(x => x.SameTarget(previous));
        // Spaces and punctuation alone do not constitute a new search.
        needsReselect = (needsReselect && (preserve || sameQuery)) || (previous != null && index < 0);
        if (index > 0 && view == 0 && !explicitSelection && !(resume && restoreSelection))
        {
            // Keep the default suggestion first only for this unchanged query.
            var first = next[index];
            next.RemoveAt(index);
            next.Insert(0, first);
            index = 0;
        }
        hits = next;
        explicitSelection = index >= 0 && explicitSelection;
        pos = Math.Max(0, index);
        offset = Math.Max(pos - 5, Math.Min(offset, pos));
        Render();
    }
    void MoveBy(int i)
    {
        if (needsReselect && hits.Count == 0)
            return;
        explicitSelection = hits.Count > 0;
        pos = needsReselect ? 0 : Math.Max(0, Math.Min(hits.Count - 1, pos + i));
        needsReselect = false;
        offset = Math.Max(pos - 5, Math.Min(offset, pos));
        Render();
    }
    void Launch(bool admin = false, bool reveal = false, bool fresh = false)
    {
        if (needsReselect || hits.Count == 0 || box.Text.Length > 0 && Entry.Norm(box.Text) == "")
            return;
        var chosen = hits[pos];
        string p = chosen.path;
        windows.Refresh();
        HidePanel();
        try
        {
            if (reveal && File.Exists(p))
            {
                Process.Start("explorer.exe", "/select,\"" + p + "\"");
                return;
            }
            if (!fresh && !admin && !reveal)
            {
                var switched = windows.Switch(chosen);
                if (switched == WindowList.SwitchResult.Activated)
                {
                    usage.Record(chosen);
                    return;
                }
                if (switched == WindowList.SwitchResult.Denied)
                {
                    Tip("已有窗口，Windows 未允许切换。可从任务栏打开。");
                    return;
                }
            }
            if (view < 0 && !fresh && !admin && !reveal)
            {
                Tip("这个窗口已经关闭");
                return;
            }
            if (fresh && !reveal && WindowList.IsBrowser(chosen) && File.Exists(chosen.target))
                p = chosen.target;
            bool packaged = p.StartsWith(Catalog.Prefix, StringComparison.Ordinal);
            if (packaged && reveal)
            {
                Process.Start("explorer.exe", "shell:AppsFolder");
                return;
            }
            if (packaged && admin)
            {
                Tip("这个应用请按 Enter 正常打开");
                return;
            }
            var info = packaged
                           ? new ProcessStartInfo(
                                 Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                                              "explorer.exe"),
                                 p)
                           : new ProcessStartInfo(p);
            info.UseShellExecute = true;
            if (fresh && WindowList.IsBrowser(chosen) && p == chosen.target)
                info.Arguments = "--new-window";
            if (File.Exists(p))
                info.WorkingDirectory = Path.GetDirectoryName(p);
            if (!reveal)
                AppProxy.Apply(chosen, info, admin);
            if (admin)
                info.Verb = "runas";
            using (var launched = Process.Start(info))
            {
                if (!admin && !reveal)
                    Remember(chosen, launched);
            }
            usage.Record(chosen);
        }
        catch (Exception ex)
        {
            Tip(ex.Message);
        }
    }
    void AddFiles(string[] paths)
    {
        foreach (string p in paths)
            if (File.Exists(p) && Regex.IsMatch(p, @"(?i)\.(exe|lnk)$"))
            {
                File.AppendAllText(custom, Path.GetFileNameWithoutExtension(p) + "\t" + p + "\t\r\n",
                                   Encoding.UTF8);
            }
        RefreshIndex();
    }
    readonly Timer retry = new Timer { Interval = 500 };
    int checks;
    void PreparePanel()
    {
        panel.ShowActivated = false;
        panel.Opacity = 0;
        panel.Show();
        panel.UpdateLayout();
        panel.Hide();
        panel.Opacity = 1;
        panel.ShowActivated = true;
    }
    void Rebind()
    {
        if (paused || IsDisposed)
            return;
        UnregisterHotKey(Handle, 1);
        UnregisterHotKey(Handle, 2);
        UnregisterHotKey(Handle, 3);
        primary = secondary = privateKey = false;
        BindKeys();
    }
    // The live panel exposes only registration flags, even when the status
    // file is stale or read-only. Bit 5 marks a live status, bit 4 means paused.
    const string HotkeyProperty = "Shade.Hotkeys.v1";
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool SetProp(IntPtr window, string key, IntPtr value);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr RemoveProp(IntPtr window, string key);
    int publishedKeys = -1;
    void PublishBindings(bool fallback, string status)
    {
        int flags = (primary ? 1 : 0) | (fallback ? 2 : 0) | (secondary ? 4 : 0) |
                    (privateKey ? 8 : 0) | (paused ? 16 : 0);
        SetProp(hwnd, HotkeyProperty, (IntPtr)(32 | flags));
        tray.Text = status;
        if (publishedKeys == flags)
            return;
        try
        {
            File.WriteAllText(Path.Combine(data, "keys.txt"), status);
            publishedKeys = flags;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    void BindKeys()
    {
        if (!primary)
        {
            UnregisterHotKey(Handle, 1);
            primary = RegisterHotKey(Handle, 1, 0x4001, 32);
        }
        if (!secondary)
            secondary = RegisterHotKey(Handle, 2, 0x4003, 32);
        if (!privateKey)
            privateKey = RegisterHotKey(Handle, 3, 0x4007, 32);
        bool fallback = !primary && RegisterHotKey(Handle, 1, 0x4005, 32);
        string status = "Shade · " +
                        (primary    ? "Alt + Space"
                         : fallback ? "Alt + Shift + Space"
                                    : "快捷键被占用") +
                        (secondary ? " · 截图 Ctrl+Alt+Space" : " · 截图键被占用") +
                        (privateKey ? " · 隐私 +Shift" : " · 隐私键被占用");
        PublishBindings(fallback, status);
    }
    public Shade(bool preview = false)
    {
        InitPanel();
        ReadMotion();
        if (preview)
            return;
        var menu = new ContextMenuStrip();
        menu.Items.Add("隐私截图    Ctrl + Alt + Shift + 空格", null,
                       (s, e) =>
                       {
                           var delay = new Timer { Interval = 240 };
                           delay.Tick += (a, b) =>
                           {
                               delay.Dispose();
                               CaptureArea(true);
                           };
                           delay.Start();
                       });
        menu.Items.Add("区域截图    Ctrl + Alt + 空格", null,
                       (s, e) =>
                       {
                           var delay = new Timer { Interval = 240 };
                           delay.Tick += (a, b) =>
                           {
                               delay.Dispose();
                               CaptureArea();
                           };
                           delay.Start();
                       });
        menu.Items.Add("打开 Shade", null, (s, e) => Toggle());
        menu.Items.Add("重置窗口位置", null, (s, e) => ResetPosition());
        var sizes = new ToolStripMenuItem("面板尺寸");
        menu.Items.Add(sizes);
        menu.Items.Add(MotionMenu());
        menu.Items.Add(LensOption());
        foreach (var title in new[] { "紧凑", "标准", "宽大" })
        {
            int id = sizes.DropDownItems.Count;
            var item = new ToolStripMenuItem(title) { Checked = sizeMode == id };
            item.Click += (s, e) =>
            {
                SetSize(id);
                foreach (ToolStripMenuItem entry in sizes.DropDownItems)
                    entry.Checked = entry == item;
            };
            sizes.DropDownItems.Add(item);
        }
        menu.Items.Add("添加应用…", null,
                       (s, e) =>
                       {
                           using (var f = new System.Windows.Forms.OpenFileDialog {
                               Filter = "应用|*.exe;*.lnk", Multiselect = true, DereferenceLinks = false
                           }) if (f.ShowDialog() == DialogResult.OK) AddFiles(f.FileNames);
                       });
        menu.Items.Add("应用代理…", null,
                       (s, e) =>
                       {
                           try
                           {
                               AppProxy.Edit(all);
                           }
                           catch (Exception ex)
                           {
                               Tip(ex.Message);
                           }
                       });
        menu.Items.Add("编辑应用与缩写", null, (s, e) => Process.Start("notepad.exe", custom));
        menu.Items.Add("编辑扫描目录", null,
                       (s, e) => Process.Start("notepad.exe", Path.Combine(data, "folders.txt")));
        menu.Items.Add("编辑游戏进程名单", null, (s, e) => Process.Start("notepad.exe", games));
        menu.Items.Add("重新注册快捷键", null, (s, e) => Rebind());
        menu.Items.Add("清空使用次数和最近记录", null,
                       (s, e) =>
                       {
                           try
                           {
                               usage.Clear();
                               Search();
                           }
                           catch (Exception ex)
                           {
                               Tip(ex.Message);
                           }
                       });
        menu.Items.Add("刷新索引和设置", null, (s, e) => RefreshIndex());
        var pause = new ToolStripMenuItem("暂停快捷键") { CheckOnClick = true };
        pause.CheckedChanged += (s, e) =>
        {
            paused = pause.Checked;
            if (paused)
            {
                UnregisterHotKey(Handle, 1);
                UnregisterHotKey(Handle, 2);
                UnregisterHotKey(Handle, 3);
                primary = secondary = privateKey = false;
                PublishBindings(false, "Shade · 快捷键已暂停");
            }
            else
                BindKeys();
        };
        menu.Items.Add(pause);
        var auto = new ToolStripMenuItem("登录时启动") { Checked = File.Exists(Login.Link) };
        auto.Click += (s, e) =>
        {
            try
            {
                Login.Set(!auto.Checked);
                auto.Checked = File.Exists(Login.Link);
            }
            catch (Exception ex)
            {
                Tip(ex.Message);
            }
        };
        menu.Items.Add(auto);
        menu.Items.Add("退出", null, (s, e) => W.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown());
        using (var iconBmp = new Bitmap(32, 32))
        {
            using (var g = Graphics.FromImage(iconBmp)) using (var p = new Pen(Color.White, 3))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.Black, 0, 0, 31, 31);
                g.DrawEllipse(p, 7, 6, 13, 13);
                g.DrawLine(p, 18, 18, 25, 25);
            }
            tray.Icon = Icon.FromHandle(iconBmp.GetHicon());
        }
        Glass.Menu(menu);
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.DoubleClick += (s, e) => Toggle();
        windows.Start();
        Disposed += (s, e) => RemoveProp(hwnd, HotkeyProperty);
        BindKeys();
        Search();
        PreparePanel();
        StartUpdates();
        RefreshIndex();
        HandleCreated += (s, e) => Rebind();
        retry.Tick += (s, e) =>
        {
            checks++;
            if (checks == 120)
                retry.Interval = 8000;
            if (paused)
                return;
            if (checks == 6 || checks == 30 || checks == 90)
                Rebind();
            else if (!primary || !secondary || !privateKey)
                BindKeys();
            if (checks == 12 && (!primary || !secondary || !privateKey))
                Tip(tray.Text);
        };
        retry.Start();
        Application.ApplicationExit += (s, e) =>
        {
            tray.Visible = false;
            tray.Dispose();
        };
    }
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    bool CheckWheel()
    {
        all = new List<Entry> { new Entry("Example One", "one"), new Entry("Example Two", "two") };
        ShowQuery();
        box.Text = "example";
        bool ok = wheelHook != IntPtr.Zero && hits.Count == 2 && !SpaceOpens();
        var info = Marshal.AllocHGlobal(32);
        try
        {
            Marshal.WriteInt32(info, 8, unchecked(-120 << 16));
            ok &= OnMouse(0, (IntPtr)0x20A, info) == (IntPtr)1;
            Application.DoEvents();
            ok &= pos == 1 && SpaceOpens();
            Marshal.WriteInt32(info, 8, 120 << 16);
            ok &= OnMouse(0, (IntPtr)0x20A, info) == (IntPtr)1;
            Application.DoEvents();
            ok &= pos == 0 && SpaceOpens();
            box.Text = "example o";
            ok &= !SpaceOpens();
            int previous = wheelSession;
            panel.Hide();
            ok &= wheelHook == IntPtr.Zero;
            ShowQuery();
            SendMessage(hwnd, WheelMessage, (IntPtr)1, (IntPtr)previous);
            ok &= !SpaceOpens();
            box.Text = "no-match";
            Navigate(1);
            ok &= !SpaceOpens();
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            panel.Hide();
        }
        return ok && wheelHook == IntPtr.Zero;
    }
    bool CheckListReturn()
    {
        box.Clear();
        foreach (int direction in new[] { -1, 1 })
        {
            view = direction;
            pos = offset = 0;
            hits = Enumerable.Range(1, 8).Select(i => new Entry("Example " + i, "test" + i)).ToList();
            Navigate(direction);
            Navigate(direction);
            if (pos != 2 || view != direction)
                return false;
            Navigate(-direction);
            if (pos != 1 || view != direction || !SpaceOpens())
                return false;
            for (int i = 0; i < 6; i++)
                Navigate(direction);
            if (pos != 7 || offset != 2)
                return false;
            for (int i = 6; i >= 0; i--)
            {
                Navigate(-direction);
                if (pos != i || view != direction || offset > pos)
                    return false;
            }
            Navigate(-direction);
            if (view != -direction || pos != 0 || offset != 0)
                return false;
        }
        return true;
    }
    void CheckFocus()
    {
        PreparePanel();
        panel.Left = -10000;
        panel.Opacity = 0;
        int focused = 0, normal = 0, alt = 0, caretNormal = 0, caretAlt = 0;
        for (int i = 0; i < 12; i++)
        {
            box.Clear();
            ShowQuery();
            if (panel.IsActive && box.IsKeyboardFocused)
                focused++;
            SendMessage(hwnd, i % 2 == 0 ? 0x102 : 0x106, (IntPtr)119, (IntPtr)1);
            bool caretAtEnd = box.CaretIndex == box.Text.Length && box.SelectionLength == 0;
            if (box.Text == "w")
            {
                if (i % 2 == 0)
                {
                    normal++;
                    if (caretAtEnd)
                        caretNormal++;
                }
                else
                {
                    alt++;
                    if (caretAtEnd)
                        caretAlt++;
                }
            }
            panel.Hide();
        }
        box.Text = "ab";
        box.Select(0, 2);
        ShowQuery();
        SendMessage(hwnd, 0x106, (IntPtr)'x', (IntPtr)1);
        bool replacedAtCaret = box.Text == "x" && box.CaretIndex == 1 && box.SelectionLength == 0;
        panel.Hide();
        File.WriteAllText(Path.Combine(data, "focus-test.txt"),
                          "Focus " + focused + "/12 Char " + normal + "/6 Alt " + alt + "/6 Wheel " +
                              CheckWheel() + " ListReturn " + CheckListReturn() + " CaretNormal " +
                              caretNormal + "/6 CaretAlt " + caretAlt + "/6 CaretReplace " + replacedAtCaret);
    }
    void Preview()
    {
        all = Index();
        windows.Refresh();
        box.Text = "chat";
        Search();
        Place();
        panel.ShowActivated = false;
        panel.Left = -10000;
        panel.Show();
        panel.UpdateLayout();
        var bmp = new M.Imaging.RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth * dpi),
                                                   (int)Math.Ceiling(panel.ActualHeight * dpi), 96 * dpi,
                                                   96 * dpi, M.PixelFormats.Pbgra32);
        box.Select(box.Text.Length, 0);
        bmp.Render((W.UIElement)panel.Content);
        var enc = new M.Imaging.PngBitmapEncoder();
        enc.Frames.Add(M.Imaging.BitmapFrame.Create(bmp));
        using (var fs = File.Create(Path.Combine(data, "preview.png"))) enc.Save(fs);
        panel.Hide();
        box.Clear();
        Search();
        panel.Left = -10000;
        panel.Show();
        panel.UpdateLayout();
        var full = panel.ActualHeight * dpi;
        panel.Hide();
        var idle = new M.Imaging.RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth * dpi),
                                                    (int)Math.Ceiling(full), 96 * dpi, 96 * dpi,
                                                    M.PixelFormats.Pbgra32);
        idle.Render((W.UIElement)panel.Content);
        var png = new M.Imaging.PngBitmapEncoder();
        png.Frames.Add(M.Imaging.BitmapFrame.Create(idle));
        using (var fs = File.Create(Path.Combine(data, "idle.png"))) png.Save(fs);
        Place();
        double original = panel.Left;
        panel.Left += 50;
        Place();
        bool reset = Math.Abs(panel.Left - original) < 1;
        bool empty = hits.Count == 0 && rows.Children.Count == 0;
        Navigate(-1);
        bool navigation = view == -1;
        Navigate(1);
        navigation &= view == 1;
        view = 0;
        Search();
        bool del = !DoubleDelete(I.Key.Back, false, 50) && !DoubleDelete(I.Key.Back, true, 60) &&
                   DoubleDelete(I.Key.Back, false, 200) && !DoubleDelete(I.Key.Delete, false, 300) &&
                   !DoubleDelete(I.Key.Delete, false, 1000) && DoubleDelete(I.Key.Delete, false, 1100);
        box.Text = "a";
        del = del && !DoubleDelete(I.Key.Back, false, 1200);
        box.Clear();
        probe = true;
        var message = Message.Create(Handle, 0x312, (IntPtr)2, (IntPtr)0x200003);
        WndProc(ref message);
        bool normalShown = shown;
        shown = false;
        var privateMessage = Message.Create(Handle, 0x312, (IntPtr)3, (IntPtr)0x200007);
        WndProc(ref privateMessage);
        probe = false;
        box.Text = "a";
        int count = rows.Children.Count;
        box.Text = "notepad";
        int exact = rows.Children.Count;
        File.WriteAllText(Path.Combine(data, "layout.txt"),
                          "Lists " + navigation + " Delete " + del + " SnipShown " + normalShown +
                              " PrivateShown " + shown + " Reset " + reset + " Empty " + empty +
                              " Height " + full + " Size " + bmp.PixelWidth + "x" + bmp.PixelHeight +
                              " Max " + count + " Unique " + exact);
        panel.Hide();
    }
    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Directory.CreateDirectory(data);

        if (args.Contains("--login"))
            File.WriteAllText(Path.Combine(data, "login.txt"), DateTime.Now.ToString("s") + " starting");
        foreach (string f in new[] { custom, games, Path.Combine(data, "folders.txt") })
            if (!File.Exists(f))
                File.WriteAllText(f, "", Encoding.UTF8);
        if (args.Contains("--test"))
        {
            var entries = Task.Run(() => Index()).GetAwaiter().GetResult();
            var results = new List<string> { "Count " + entries.Count,
                                             "Privacy " + (Snip.CheckPrivacy() && Editor.CheckPrivacy()),
                                             "DragCleanup " + DragFiles.Check(),
                                             "Crop " + Snip.Check(),
                                             "Game " + CheckGameProtection(),
                                             Editor.Test(data) };
            using (var reopened = ReadPhoto(Path.Combine(data, "editor-output.png")))
                results.Add("Reopen " + (reopened.Width == 620));
            var historyFile = Path.Combine(data, "test-usage.tsv");
            var history = new Usage(historyFile);
            history.Clear();
            var word = new Entry("Word", "a");
            var dummy = new Entry("WorkBuddy", "b");
            var pool = new[] { word, dummy };
            history.Record(word);
            bool learning = history.Results(pool, "wor").First() == word;
            history.Record(dummy);
            history.Record(dummy);
            history = new Usage(historyFile);
            results.Add("Learning " + (learning && history.Results(pool, "wor").First() == dummy &&
                                       history.Results(pool, "word").First() == word));
            results.Add("Recent " + (history.Recent(pool.ToList()).SequenceEqual(new[] { dummy, word })));
            using (var windows = new WindowList())
            {
                windows.Refresh();
                var edgeEntry = entries.FirstOrDefault(a => a.baseName == "microsoftedge");
                results.Add("Edge " + (edgeEntry != null && WindowList.IsBrowser(edgeEntry)) + " Active " +
                            windows.Active(entries).Count + " EdgeRunning " +
                            (edgeEntry != null && windows.Running(edgeEntry)));
            }
            history.Clear();
            results.Add("Reset " + (new FileInfo(historyFile).Length == 0));
            var testUsage = new Usage(null);
            foreach (var q in new[] { "muse",   "tailscale",  "edge",       "chat", "chatgpt", "gpt",
                                      "wor",    "word",       "workbuddy",  "dsh",  "wx",      "微信",
                                      "weixin", "powershell", "ps",         "jsb",  "jsq",     "rwglq",
                                      "cmd",    "wj",         "zzzzxxxxxxx" })
            {
                var match = testUsage.Results(entries, q).FirstOrDefault();
                results.Add(q + " " + (match == null ? "-" : match.name));
            }
            File.WriteAllLines(Path.Combine(data, "test.txt"), results);
            return;
        }
        if (args.Contains("--updates-test"))
        {
            try
            {
                using (var test = new Shade(true)) test.CheckUpdates();
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(data, "updates-test.txt"), ex.ToString());
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Contains("--wake-test"))
        {
            using (var test = new Shade(true)) test.WakeTest();
            return;
        }
        if (args.Contains("--focus-test"))
        {
            try
            {
                using (var test = new Shade(true)) test.CheckFocus();
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(data, "focus-test.txt"), ex.ToString());
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Contains("--preview"))
        {
            try
            {
                using (var test = new Shade(true)) test.Preview();
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(data, "layout.txt"), ex.ToString());
                Environment.ExitCode = 1;
            }
            return;
        }
        bool first;
        using (var mutex = new System.Threading.Mutex(true, @"Local\ShadeLauncherV1", out first))
        {
            if (!first)
                return;
            using (var files = DragFiles.Current)
            {
                files.Recover();
                using (var shade = new Shade())
                {
                    if (args.Contains("--login"))
                        File.WriteAllText(Path.Combine(data, "login.txt"),
                                          DateTime.Now.ToString("s") + " ready");
                    W.Threading.Dispatcher.Run();
                    shade.StopUpdates();
                    shade.StopWheel();
                    shade.windows.Dispose();
                    shade.tray.Dispose();
                }
            }
        }
    }
}
class Snip : Form
{
    public Point Origin;
    public Bitmap Result;
    Bitmap frame, mist;
    Point start;
    Rectangle area;
    bool selecting;
    public Snip(Bitmap test = null, bool privacy = false)
    {
        var b = test == null ? SystemInformation.VirtualScreen : new Rectangle(0, 0, test.Width, test.Height);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = b;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        frame = test ?? new Bitmap(b.Width, b.Height);
        if (test == null)
            using (var g = Graphics.FromImage(frame)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
        Shown += (s, e) =>
        {
            Bounds = b;
            Activate();
        };

        MouseDown += (s, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                selecting = false;
                Close();
                return;
            }
            if (e.Button != MouseButtons.Left)
                return;
            start = e.Location;
            selecting = true;
            if (mist == null)
                mist = Glass.FrostFrame(frame, 11, 123);
        };
        MouseMove += (s, e) =>
        {
            if (selecting)
            {
                UpdateArea(e.Location);
                Invalidate();
            }
        };
        MouseUp += (s, e) =>
        {
            if (!selecting || e.Button != MouseButtons.Left)
                return;
            selecting = false;
            UpdateArea(e.Location);
            if (area.Width > 1 && area.Height > 1)
            {
                Origin = PointToScreen(area.Location);
                Result = frame.Clone(area, frame.PixelFormat);
                if (!privacy)
                    try
                    {
                        Clipboard.SetImage(Result);
                    }
                    catch (ExternalException)
                    {
                    }
            }
            Close();
        };
    }
    [DllImport("user32")]
    static extern uint GetClipboardSequenceNumber();
    public static bool CheckPrivacy()
    {
        uint before = GetClipboardSequenceNumber();
        using (var snip = new Snip(new Bitmap(200, 120), true))
        {
            snip.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 20, 20, 0));
            snip.OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 120, 80, 0));
            using (var image = snip.Result) return image != null && image.Width == 100 &&
                image.Height == 60 && before == GetClipboardSequenceNumber();
        }
    }
    public static bool Check()
    {
        var pic = new Bitmap(400, 300);
        pic.SetPixel(44, 51, Color.Red);
        using (var s = new Snip(pic))
        {
            s.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 144, 101, 0));
            s.start = new Point(144, 101);
            s.UpdateArea(new Point(44, 51));
            using (var crop = pic.Clone(s.area, pic.PixelFormat))
            {
                s.OnMouseDown(new MouseEventArgs(MouseButtons.Right, 1, 44, 51, 0));
                return !s.selecting && s.Result == null && crop.Width == 100 && crop.Height == 50 &&
                       crop.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb();
            }
        }
    }
    void UpdateArea(Point p)
    {
        area = Rectangle.Intersect(ClientRectangle,
                                   Rectangle.FromLTRB(Math.Min(p.X, start.X), Math.Min(p.Y, start.Y),
                                                      Math.Max(p.X, start.X), Math.Max(p.Y, start.Y)));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (!selecting || mist == null)
        {
            g.DrawImageUnscaled(frame, 0, 0);
            using (var b = new SolidBrush(Color.FromArgb(55, 19, 20, 24)))
                g.FillRectangle(b, ClientRectangle);
            return;
        }
        g.DrawImageUnscaled(mist, 0, 0);
        if (area.Width < 1 || area.Height < 1)
            return;
        g.DrawImage(frame, area, area, GraphicsUnit.Pixel);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var glow = new Pen(Color.FromArgb(45, 200, 225, 255), 5)) g.DrawRectangle(glow, area);
        using (var edge = new Pen(Color.FromArgb(224, 225, 238, 255), 1.4f)) g.DrawRectangle(edge, area);
        foreach (int x in new[] { area.Left, area.Right })
            foreach (int y in new[] { area.Top, area.Bottom })
                g.FillEllipse(Brushes.White, x - 3, y - 3, 6, 6);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && mist != null)
            mist.Dispose();
        if (disposing && frame != null)
            frame.Dispose();
        base.Dispose(disposing);
    }
}

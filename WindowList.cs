using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text.RegularExpressions;

sealed class WindowList : IDisposable
{
    delegate bool Visitor(IntPtr h, IntPtr arg);
    delegate void Change(IntPtr hook, uint kind, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32")]
    static extern bool EnumWindows(Visitor visit, IntPtr arg);
    [DllImport("user32")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32")]
    static extern bool ShowWindowAsync(IntPtr h, int command);
    [DllImport("user32")]
    static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32")]
    static extern IntPtr GetWindow(IntPtr h, int kind);
    [DllImport("user32")]
    static extern IntPtr GetLastActivePopup(IntPtr h);
    [DllImport("user32")]
    static extern int GetWindowLong(IntPtr h, int n);
    [DllImport("user32")]
    static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, StringBuilder name, int length);
    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("dwmapi")]
    static extern int DwmGetWindowAttribute(IntPtr h, int key, out int value, int size);
    [DllImport("user32")]
    static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, Change callback, uint process,
                                         uint thread, uint flags);
    [DllImport("user32")]
    static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("kernel32")]
    static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32")]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int length);
    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetApplicationUserModelId(IntPtr h, ref uint length, StringBuilder name);

    readonly List<IntPtr> order = new List<IntPtr>();
    readonly Change callback;
    IntPtr hook;
    readonly int self = Process.GetCurrentProcess().Id;
    sealed class Item
    {
        public int pid;
        public IntPtr h;
        public string path, appId;
    }
    List<Item> items = new List<Item>();
    public WindowList()
    {
        callback = Changed;
    }
    public void Start()
    {
        hook = SetWinEventHook(3, 3, IntPtr.Zero, callback, 0, 0, 2);
    }
    void Changed(IntPtr token, uint kind, IntPtr h, int obj, int child, uint thread, uint time)
    {
        if (h == IntPtr.Zero)
            return;
        order.Remove(h);
        order.Insert(0, h);
        if (order.Count > 128)
            order.RemoveAt(128);
    }
    public void Dispose()
    {
        if (hook != IntPtr.Zero)
            UnhookWinEvent(hook);
        hook = IntPtr.Zero;
    }
    static bool EqualsPath(string x, string y)
    {
        return !string.IsNullOrEmpty(x) && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
    }
    public static void Resolve(List<Entry> apps)
    {
        dynamic shell = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var a in apps.Where(x => x.path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)))
            {
                dynamic link = null;
                try
                {
                    link = shell.CreateShortcut(a.path);
                    string exe = link.TargetPath, args = link.Arguments;
                    if (string.IsNullOrWhiteSpace(exe) ||
                        !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.IsNullOrWhiteSpace(args) &&
                        !Regex.IsMatch(args, @"^--source-shortcut-location=[\w-]+$"))
                        continue;
                    a.target = exe;
                }
                catch (COMException)
                {
                }
                finally
                {
                    if (link != null)
                        Marshal.ReleaseComObject(link);
                }
            }
        }
        catch (COMException)
        {
        }
        finally
        {
            if (shell != null)
                Marshal.ReleaseComObject(shell);
        }
    }
    public void Refresh()
    {
        var found = new List<Item>();
        EnumWindows(
            (h, arg) =>
            {
                try
                {
                    if (!IsWindowVisible(h) || GetWindowTextLengthW(h) == 0)
                        return true;
                    int pid, cloaked;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == self || pid == 0)
                        return true;
                    int ex = GetWindowLong(h, -20);
                    if ((ex & 0x08000080) != 0 || (GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0))
                        return true;
                    if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0)
                        return true;
                    var handle = OpenProcess(0x1000, false, pid);
                    if (handle == IntPtr.Zero)
                        return true;
                    try
                    {
                        var buf = new StringBuilder(2048);
                        int size = buf.Capacity;
                        if (!QueryFullProcessImageName(handle, 0, buf, ref size))
                            return true;
                        string path = buf.ToString(), name = Path.GetFileNameWithoutExtension(path);
                        if (Regex.IsMatch(name,
                                          @"^(SearchHost|StartMenuExperienceHost|ShellExperienceHost|" +
                                          @"TextInputHost|LockApp|ApplicationFrameHost)$",
                                          RegexOptions.IgnoreCase))
                            return true;
                        if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                        {
                            buf.Clear();
                            GetClassName(h, buf, buf.Capacity);
                            if (buf.ToString() != "CabinetWClass")
                                return true;
                        }
                        buf.Clear();
                        uint n = (uint)buf.Capacity;
                        string appId =
                            GetApplicationUserModelId(handle, ref n, buf) == 0 ? Catalog.Prefix + buf : null;
                        found.Add(new Item { h = h, pid = pid, path = path, appId = appId });
                    }
                    finally
                    {
                        CloseHandle(handle);
                    }
                }
                catch (Exception)
                {
                }
                return true;
            },
            IntPtr.Zero);
        var foreground = GetForegroundWindow();
        items = found.OrderBy(x => x.h == foreground     ? -1
                                   : order.Contains(x.h) ? order.IndexOf(x.h)
                                                         : 999)
                    .ToList();
    }
    static bool Matches(Entry app, Item w)
    {
        if (EqualsPath(app.target, w.path) || EqualsPath(app.target, w.appId))
            return true;
        if (app.target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            return false;
        var exe = Path.GetFileName(w.path);
        if (app.baseName == "microsoftedge" || app.baseName == "msedge")
            return EqualsPath(exe, "msedge.exe");
        if (app.baseName == "googlechrome")
            return EqualsPath(exe, "chrome.exe");
        if (app.baseName == "记事本")
            return EqualsPath(exe, "notepad.exe");
        if (app.baseName == "计算器")
            return EqualsPath(exe, "CalculatorApp.exe");
        return false;
    }
    public bool Running(Entry app)
    {
        return items.Any(w => Matches(app, w));
    }
    public List<Entry> Active(List<Entry> all)
    {
        var result = new List<Entry>();
        foreach (var w in items)
        {
            if (result.Any(existing => Matches(existing, w)))
                continue;
            var a = all.Where(e => Matches(e, w)).OrderByDescending(e => e.rank).FirstOrDefault();
            if (a == null)
                a = new Entry(Path.GetFileNameWithoutExtension(w.path), w.appId ?? w.path);
            result.Add(a);
        }
        return result;
    }
    public enum SwitchResult { NotFound, Activated, Denied }
    internal static SwitchResult ActivationResult(bool accepted, bool foreground)
    {
        return accepted || foreground ? SwitchResult.Activated : SwitchResult.Denied;
    }
    public SwitchResult Switch(Entry app)
    {
        var w = items.FirstOrDefault(x => Matches(app, x));
        if (w == null)
            return SwitchResult.NotFound;
        int pid;
        GetWindowThreadProcessId(w.h, out pid);
        if (pid != w.pid || !IsWindowVisible(w.h))
            return SwitchResult.NotFound;
        if (IsIconic(w.h))
            ShowWindowAsync(w.h, 9);
        IntPtr popup = GetLastActivePopup(w.h);
        var target = IsWindowVisible(popup) ? popup : w.h;
        return ActivationResult(SetForegroundWindow(target), GetForegroundWindow() == target);
    }
    public static bool IsBrowser(Entry a)
    {
        return Regex.IsMatch(Path.GetFileName(a.target ?? ""), @"^(msedge|chrome|brave|vivaldi)\.exe$",
                             RegexOptions.IgnoreCase);
    }
}

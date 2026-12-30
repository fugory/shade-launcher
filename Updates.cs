using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class Shade
{
    static readonly Environment.SpecialFolder[] roots = { Environment.SpecialFolder.DesktopDirectory,
                                                          Environment.SpecialFolder.CommonDesktopDirectory,
                                                          Environment.SpecialFolder.Programs,
                                                          Environment.SpecialFolder.CommonPrograms };
    readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
    readonly Timer changes = new Timer { Interval = 900 }, periodic = new Timer { Interval = 1800000 },
                   miss = new Timer { Interval = 500 }, regain = new Timer { Interval = 65 };
    bool refreshAgain, monitoring, stopped;
    DateTime nextMiss;

    void Watch(string path)
    {
        if (!Directory.Exists(path))
            return;
        var w = new FileSystemWatcher();
        try
        {
            w.Path = path;
            w.IncludeSubdirectories = true;
            w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
            w.SynchronizingObject = this;
            w.Created += Changed;
            w.Deleted += Changed;
            w.Renamed += Changed;
            w.Changed += Changed;
            w.Error += (s, e) => QueueRefresh();
            w.EnableRaisingEvents = true;
            watchers.Add(w);
        }
        catch (IOException)
        {
            w.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
            w.Dispose();
        }
        catch (ArgumentException)
        {
            w.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            w.Dispose();
        }
    }
    static bool Relevant(string name)
    {
        return string.IsNullOrEmpty(name) || !Path.HasExtension(name) ||
               name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }
    void Changed(object sender, FileSystemEventArgs e)
    {
        var renamed = e as RenamedEventArgs;
        if (Relevant(e.Name) || (renamed != null && Relevant(renamed.OldName)))
            QueueRefresh();
    }
    void QueueRefresh()
    {
        if (stopped)
            return;
        changes.Stop();
        changes.Start();
    }
    void StartUpdates(string fixture = null)
    {
        monitoring = true;
        changes.Tick += (s, e) =>
        {
            changes.Stop();
            RefreshIndex();
        };
        periodic.Tick += (s, e) => RefreshIndex();
        miss.Tick += (s, e) =>
        {
            miss.Stop();
            if (!panelWanted || !panel.IsVisible || busy || view != 0 || DateTime.UtcNow < nextMiss ||
                !WeakMatch())
                return;
            nextMiss = DateTime.UtcNow.AddSeconds(30);
            RefreshIndex();
        };
        if (fixture != null)
            Watch(fixture);
        else
            foreach (var root in roots)
                Watch(Environment.GetFolderPath(root));
        periodic.Start();
    }
    bool WeakMatch()
    {
        var q = Entry.Norm(box.Text);
        return q.Length >= 2 && !hits.Any(x => x.Score(q) - x.rank >= 800);
    }
    void QueryChanged()
    {
        if (!monitoring)
            return;
        miss.Stop();
        if (panelWanted && !waitingForDrop && WeakMatch())
            miss.Start();
    }
    bool IndexIsCurrent()
    {
        // Scans are serialized. Either flag means a newer request is waiting.
        return !stopped && !refreshAgain && !changes.Enabled;
    }
    void RefreshIndex()
    {
        if (stopped)
            return;
        if (busy)
        {
            refreshAgain = true;
            return;
        }
        busy = true;
        Task.Run(() => new { apps = Index(),
                             gameNames =
                                 File.ReadAllLines(games)
                                     .Select(x => Regex.Replace(x.Trim().ToLowerInvariant(), @"\.exe$", ""))
                                     .ToArray() })
            .ContinueWith(t =>
                          {
                              if (stopped || panel.Dispatcher.HasShutdownStarted)
                                  return;
                              panel.Dispatcher.BeginInvoke(
                                  new Action(() =>
                                             {
                                                 if (stopped)
                                                     return;
                                                 busy = false;
                                                 if (t.IsFaulted)
                                                     Tip(t.Exception.GetBaseException().Message);
                                                 else if (IndexIsCurrent())
                                                 {
                                                     excluded = t.Result.gameNames;
                                                     ApplyIndex(t.Result.apps);
                                                 }
                                                 if (refreshAgain)
                                                 {
                                                     refreshAgain = false;
                                                     QueueRefresh();
                                                 }
                                             }));
                          });
    }
    void ApplyIndex(List<Entry> updated)
    {
        all = updated;
        Search(true);
    }
    void StopUpdates()
    {
        stopped = true;
        foreach (var w in watchers)
            w.Dispose();
        changes.Dispose();
        periodic.Dispose();
        miss.Dispose();
        regain.Dispose();
    }

    static bool SpinFor(Func<bool> ready)
    {
        var sw = Stopwatch.StartNew();
        while (!ready() && sw.ElapsedMilliseconds < 10000)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(15);
        }
        return ready();
    }
    void CheckUpdates()
    {
        var log = new List<string>();
        string dir = Path.Combine(Path.GetTempPath(), "shade-watch-" + Guid.NewGuid().ToString("N"));
        string link = Path.Combine(dir, "sample.lnk");
        Directory.CreateDirectory(dir);
        try
        {
            var handle = Handle;
            StartUpdates(dir);
            panel.ShowActivated = false;
            panel.Opacity = 0;
            panel.Left = -10000;
            panel.Show();
            File.WriteAllBytes(link, new byte[0]);
            bool watch = SpinFor(() => all.Count > 0 && !busy);
            log.Add("Watcher " + watch);

            foreach (string name in new[] { "muse", "tailscale" })
            {
                box.Text = name;
                log.Add(name + " " + (hits.Count > 0 ? hits[0].name : "-"));
            }
            all = new List<Entry>();
            box.Clear();
            box.Text = "muse";
            bool fallback = SpinFor(() => all.Count > 0 && !busy);
            log.Add("Fallback " + fallback + " Cooldown " + (nextMiss > DateTime.UtcNow) + " Query " +
                    (box.Text == "muse"));
            var a = new Entry("SearchA", "a");
            var b = new Entry("SearchB", "b");
            all = new List<Entry> { a, b };
            box.Text = "search";
            MoveBy(1);
            string path = hits[pos].path;
            ApplyIndex(new List<Entry> { b, a });
            log.Add("Selection " + (explicitSelection && hits[pos].path == path));
            var steam = new LaunchStamp { pid = 123, exe = @"C:\Steam\steam.exe" };
            var game = new LaunchStamp { exe = @"C:\LeiGod_Acc\leigod_launcher.exe" };
            bool guard = steam.Matches(123, "") && steam.Matches(234, @"C:\Steam\bin\steamwebhelper.exe") &&
                         !steam.Matches(234, @"C:\Steam\steamapps\game.exe") &&
                         game.Matches(234, @"C:\LeiGod_Acc\leigod.exe") &&
                         !game.Matches(234, @"C:\Tools\leigod.exe") && Fresh(14999, 0) && !Fresh(15000, 0);
            log.Add("LaunchGuard " + guard);
            log.Add("BoundedRecovery " +
                    (CanRestore(true, 1, true, false) && !CanRestore(true, 2, true, false) &&
                     !CanRestore(false, 0, true, false) && !CanRestore(true, 0, false, false) &&
                     !CanRestore(true, 0, true, true)));
            launches.Add(new LaunchStamp { time = Environment.TickCount });
            manualLeave = true;
            LostPanel();
            HidePanelAndWait();
            log.Add("ManualLeave " + (!panel.IsVisible && !regain.Enabled));
            File.WriteAllLines(Path.Combine(data, "updates-test.txt"), log);
        }
        finally
        {
            HidePanelAndWait();
            StopUpdates();
            File.Delete(link);
            Directory.Delete(dir, false);
        }
    }
    // Keep only short-lived launch identities. Never capture or replay typed
    // keys.
    sealed class LaunchStamp
    {
        internal int pid, time;
        internal string exe;
        internal bool Matches(int id, string path)
        {
            if (pid > 0 && pid == id)
                return true;
            if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(path))
                return false;
            if (string.Equals(path, exe, StringComparison.OrdinalIgnoreCase))
                return true;
            string root = Path.GetDirectoryName(exe);
            if (string.IsNullOrEmpty(root) ||
                !path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                return false;
            string launcher = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            string child = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            return (launcher == "steam" && child == "steamwebhelper") ||
                   (launcher.EndsWith("_launcher") && launcher == child + "_launcher");
        }
    }
    readonly List<LaunchStamp> launches = new List<LaunchStamp>();
    int recoveries, lostAt;
    bool manualLeave, restoreSelection, resume;
    [DllImport("user32")]
    static extern short GetAsyncKeyState(int key);
    [DllImport("user32")]
    static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    void Remember(Entry item, Process process)
    {
        Prune();
        int pid = 0;
        if (process != null)
            try
            {
                pid = process.Id;
            }
            catch (InvalidOperationException)
            {
            }
        string exe = item.target;
        if (string.IsNullOrEmpty(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            exe = null;
        if (item.path.StartsWith(Catalog.Prefix, StringComparison.Ordinal))
            pid = 0;
        if (pid != 0 || exe != null)
            launches.Add(new LaunchStamp { pid = pid, exe = exe, time = Environment.TickCount });
    }
    static bool Fresh(int now, int then)
    {
        return unchecked((uint)(now - then)) < 15000;
    }
    void Prune()
    {
        int now = Environment.TickCount;
        launches.RemoveAll(x => !Fresh(now, x.time));
    }
    bool Leaving()
    {
        // Plain Tab belongs to result navigation. Only Alt+Tab leaves Shade.
        return manualLeave || GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 ||
               GetAsyncKeyState(4) < 0 || GetAsyncKeyState(91) < 0 || GetAsyncKeyState(92) < 0 ||
               (GetAsyncKeyState(9) < 0 && GetAsyncKeyState(18) < 0);
    }

    Entry restoreEntry;
    int restoreStart, restoreLength;
    IntPtr interruptedBy;

    void SaveQueryPosition()
    {
        restoreSelection = explicitSelection && pos >= 0 && pos < hits.Count;
        restoreEntry = restoreSelection ? hits[pos] : null;
        restoreStart = box.SelectionStart;
        restoreLength = box.SelectionLength;
    }

    void RestoreQueryPosition()
    {
        regain.Stop();
        resume = false;
        if (restoreSelection && !needsReselect)
        {
            int index = hits.FindIndex(x => x.SameTarget(restoreEntry));
            if (index >= 0)
                MoveBy(index - pos);
            else
            {
                explicitSelection = false;
                needsReselect = true;
                Render();
            }
        }
        int start = Math.Min(restoreStart, box.Text.Length);
        box.Select(start, Math.Min(restoreLength, box.Text.Length - start));
        restoreEntry = null;
        restoreSelection = false;
    }

    void LostPanel()
    {
        // HidePanel clears the live selection before the delayed HWND hide.
        // Its Deactivated notification must not replace the saved selection.
        if (!panelWanted || !panel.IsVisible || regain.Enabled)
            return;
        if (waitingForDrop)
        {
            StopWheel();
            return;
        }
        Prune();
        if (launches.Count == 0 || Leaving() || panelDragging)
        {
            HidePanel();
            return;
        }
        SaveQueryPosition();
        // Retain the existing click observer during the short recovery window.
        // Wheel navigation still requires the panel to be in the foreground.
        wheelSession++;
        lostAt = Environment.TickCount;
        interruptedBy = GetForegroundWindow();
        if (interruptedBy == hwnd)
            interruptedBy = IntPtr.Zero;
        regain.Start();
        // Try a known interrupter on the next dispatcher turn. Use the timer
        // when Windows is still handing off the foreground.
        if (interruptedBy != IntPtr.Zero)
        {
            int session = showId;
            panel.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
            {
                if (session == showId && regain.Enabled && GetForegroundWindow() == interruptedBy)
                    TryRegain();
            }));
        }
    }
    static bool CanRestore(bool matched, int attempts, bool unchanged, bool left)
    {
        return matched && attempts < 2 && unchanged && !left;
    }

    bool MatchLaunch(IntPtr other)
    {
        if (other == IntPtr.Zero)
            return false;
        int id;
        GetWindowThreadProcessId(other, out id);
        try
        {
            using (var p = Process.GetProcessById(id))
            {
                string name = p.ProcessName.ToLowerInvariant();
                if (name == "consent" || name == "explorer" || name == "credentialuibroker" ||
                    name == "logonui")
                    return false;
                using (var self = Process.GetCurrentProcess())
                    if (id == self.Id)
                        return false;
                string file = p.MainModule.FileName;
                return launches.Any(x => x.Matches(id, file));
            }
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        catch (NotSupportedException) { }
        return false;
    }

    void TryRegain()
    {
        if (!regain.Enabled)
            return;
        if (!panelWanted || !panel.IsVisible || waitingForDrop)
        {
            regain.Stop();
            return;
        }
        var other = GetForegroundWindow();
        if (other == hwnd)
        {
            RestoreQueryPosition();
            StartWheel();
            FocusQuery();
            return;
        }
        Prune();
        if (Leaving() || launches.Count == 0 || Protected() || !Fresh(Environment.TickCount, lostAt))
        {
            HidePanel();
            return;
        }
        if (other == IntPtr.Zero && unchecked((uint)(Environment.TickCount - lostAt)) < 300)
            return; // Timer stays armed until Windows has a foreground window.

        bool match = (interruptedBy == IntPtr.Zero || interruptedBy == other) && MatchLaunch(other);
        ResolveInterruption(other, match, GetForegroundWindow, () => SetForegroundWindow(hwnd));
    }

    // Recheck the foreground after resolving the process and after attempting
    // activation. A second focus change invalidates the original decision.
    void ResolveInterruption(IntPtr other, bool match, Func<IntPtr> foreground, Action activate)
    {
        if (CanRestore(match, recoveries, foreground() == other, Leaving()))
        {
            recoveries++;
            activate();
            // Activated may already have restored focus synchronously.
            if (!regain.Enabled)
                return;
            if (foreground() == hwnd)
            {
                RestoreQueryPosition();
                StartWheel();
                FocusQuery();
                return;
            }
        }
        resume = match && !Leaving() && foreground() == other &&
                 (box.Text.Length != 0 || restoreSelection);
        HidePanel();
    }
}

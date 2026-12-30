using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using A = System.Windows.Media.Animation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using W = System.Windows;
using System.Windows.Threading;

partial class Shade
{
    readonly System.Threading.SemaphoreSlim iconWorkers = new System.Threading.SemaphoreSlim(2);
    readonly Dictionary<Entry, Task<M.Imaging.BitmapSource>> loading =
        new Dictionary<Entry, Task<M.Imaging.BitmapSource>>();
    static M.Imaging.BitmapSource IconBitmap(IntPtr handle)
    {
        var source = W.Interop.Imaging.CreateBitmapSourceFromHIcon(
            handle, W.Int32Rect.Empty, M.Imaging.BitmapSizeOptions.FromEmptyOptions());
        source.Freeze();
        return source;
    }
    void LoadIcon(Entry item, C.Image target)
    {
        if (item.icon != null)
        {
            target.Source = item.icon;
            return;
        }
        Task<M.Imaging.BitmapSource> task;
        if (!loading.TryGetValue(item, out task))
        {
            task =
                Task.Run(async () =>
                         {
                             await iconWorkers.WaitAsync().ConfigureAwait(false);
                             try
                             {
                                 try
                                 {
                                     using (var icon = Catalog.GetIcon(
                                                item.path)) if (icon != null) return IconBitmap(icon.Handle);
                                 }
                                 catch (Exception)
                                 {
                                 }
                                 return IconBitmap(SystemIcons.Application.Handle);
                             }
                             finally
                             {
                                 iconWorkers.Release();
                             }
                         });
            loading[item] = task;
        }
        SetIconWhenReady(item, target, task);
    }
    void SetIconWhenReady(Entry item, C.Image target, Task<M.Imaging.BitmapSource> task)
    {
        // Do not capture the ambient (WinForms) synchronization context here:
        // a late icon continuation would post to a disposed control after a
        // test/exit and terminate the process. Marshal explicitly to the WPF
        // dispatcher instead.
        task.ContinueWith(t =>
        {
            var dispatcher = panel.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                return;
            var image = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
            try
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (image != null)
                        {
                            item.icon = image;
                            target.Source = image;
                        }
                    }
                    finally
                    {
                        loading.Remove(item);
                    }
                }));
            }
            catch (InvalidOperationException)
            {
            }
        }, TaskScheduler.Default);
    }
    enum Motion
    {
        On,
        System,
        Off
    }
    readonly string motionPath = Path.Combine(data, "motion.txt");
    Motion motion = Motion.On;
    readonly M.ScaleTransform reveal = new M.ScaleTransform();
    bool animateReveal;

    System.Windows.Forms.ToolStripMenuItem MotionMenu()
    {
        var menu = new System.Windows.Forms.ToolStripMenuItem("唤醒动效");
        var labels = new[] { "开启", "跟随系统", "关闭" };
        foreach (Motion value in Enum.GetValues(typeof(Motion)))
        {
            Motion choice = value;
            var item = new System.Windows.Forms.ToolStripMenuItem(labels[(int)value]);
            item.Checked = choice == motion;
            item.Click += (sender, args) =>
            {
                try
                {
                    File.WriteAllText(motionPath, choice.ToString());
                }
                catch (IOException ex)
                {
                    Tip(ex.Message);
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    Tip(ex.Message);
                    return;
                }
                motion = choice;
                foreach (System.Windows.Forms.ToolStripMenuItem option in menu.DropDownItems)
                    option.Checked = option == item;
            };
            menu.DropDownItems.Add(item);
        }
        return menu;
    }
    void ReadMotion()
    {
        Motion saved;
        if (File.Exists(motionPath) && Enum.TryParse(File.ReadAllText(motionPath).Trim(), out saved) &&
            Enum.IsDefined(typeof(Motion), saved))
            motion = saved;
    }
    static A.DoubleAnimation Ease(double from, double to)
    {
        return new A.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(160)) {
            EasingFunction = new A.QuadraticEase { EasingMode = A.EasingMode.EaseOut },
            FillBehavior = A.FillBehavior.Stop
        };
    }
    const double RevealStart = .94;
    void PrepareAppearance()
    {
        animateReveal =
            motion == Motion.On || (motion == Motion.System && W.SystemParameters.ClientAreaAnimation);
        reveal.BeginAnimation(M.ScaleTransform.ScaleXProperty, null);
        reveal.BeginAnimation(M.ScaleTransform.ScaleYProperty, null);
        reveal.ScaleX = reveal.ScaleY = animateReveal ? RevealStart : 1;
        surface.RenderTransform = reveal;
        UpdateRevealOrigin();
        UpdateCornerRadius();
        UpdateRimLight();
        var edge = (C.Border)panel.FindName("EdgeGlow");
        edge.BeginAnimation(W.UIElement.OpacityProperty, null);
        edge.Opacity = animateReveal ? .68 : 0;
        EnableLiveGlass();
    }
    void StartAppearance()
    {
        if (animateReveal)
        {
            var edge = (C.Border)panel.FindName("EdgeGlow");
            reveal.ScaleX = reveal.ScaleY = 1;
            edge.Opacity = 0;
            UpdateRevealOrigin();
            reveal.BeginAnimation(M.ScaleTransform.ScaleXProperty, Ease(RevealStart, 1));
            reveal.BeginAnimation(M.ScaleTransform.ScaleYProperty, Ease(RevealStart, 1));
            edge.BeginAnimation(W.UIElement.OpacityProperty, Ease(.68, 0));
        }
        int id = showId;
        StartLiveGlass();
        clickTimer.Start();
        UpdateClickThrough();
        panel.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                     new Action(() =>
                                                {
                                                    if (panelWanted && panel.IsVisible && id == showId)
                                                    {
                                                        windows.Refresh();
                                                        if (hits.Count > 0)
                                                            Render();
                                                    }
                                                }));
    }
    Stopwatch wakeClock;
    List<string> samples;
    void Stamp(string phase)
    {
        if (wakeClock != null)
            samples.Add(phase + "=" + wakeClock.Elapsed.TotalMilliseconds.ToString("F1"));
    }

    void MeasureReveal()
    {
        var frames = new Dictionary<string, M.Imaging.BitmapSource>();
        var loop = new DispatcherFrame();
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        EventHandler capture = (sender, args) =>
        {
            double current = reveal.ScaleX;
            string phase = current < .955      ? "start"
                           : current < .99     ? "middle"
                           : current >= .99999 ? "end"
                                               : null;
            if (phase == null || frames.ContainsKey(phase))
                return;
            var bitmap = new M.Imaging.RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth * dpi),
                                                          (int)Math.Ceiling(panel.ActualHeight * dpi),
                                                          96 * dpi, 96 * dpi, M.PixelFormats.Pbgra32);
            bitmap.Render(panel);
            frames.Add(phase, bitmap);
            samples.Add(phase + " scale=" + current.ToString("F4"));
            if (phase == "end")
                loop.Continue = false;
        };
        timeout.Tick += (sender, args) => loop.Continue = false;
        samples.Add("systemAnimation=" + W.SystemParameters.ClientAreaAnimation + " choice=" + motion);
        SendMessage(Handle, 0x312, (IntPtr)1, (IntPtr)0x200001);
        panel.UpdateLayout();
        capture(null, EventArgs.Empty);
        M.CompositionTarget.Rendering += capture;
        timeout.Start();
        try
        {
            Dispatcher.PushFrame(loop);
        }
        finally
        {
            timeout.Stop();
            M.CompositionTarget.Rendering -= capture;
            panel.Hide();
        }
        foreach (var pair in frames)
        {
            var encoder = new M.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(M.Imaging.BitmapFrame.Create(pair.Value));
            using (var stream = File.Create(Path.Combine(data, "wake-" + pair.Key + ".png")))
                encoder.Save(stream);
        }
    }

    void WakeTest()
    {
        all = Index();
        PreparePanel();
        samples = new List<string>();
        for (int i = 0; i < 8; i++)
        {
            samples.Add("Trial " + (i + 1));
            wakeClock = Stopwatch.StartNew();
            SendMessage(Handle, 0x312, (IntPtr)1, (IntPtr)0x200001);
            Stamp("toggle-return");
            SendMessage(hwnd, 0x102, (IntPtr)'s', (IntPtr)1);
            Stamp("first-char-return");
            panel.UpdateLayout();
            Stamp("candidate-layout");
            foreach (char c in "team")
                SendMessage(hwnd, 0x102, (IntPtr)c, (IntPtr)1);
            samples.Add("input=" + (box.Text == "steam") + " focus=" + box.IsKeyboardFocused);
            wakeClock = null;
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(190) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
            var transform = surface.RenderTransform as M.ScaleTransform;
            samples.Add("settled=" + (transform != null && Math.Abs(transform.ScaleX - 1) < .001) +
                        " inputStable=" + (box.Text == "steam") +
                        " foreground=" + (GetForegroundWindow() == hwnd));
            if (panel.IsVisible)
                panel.Hide();
        }
        for (int n = 0; n < 3; n++)
        {
            Toggle();
            Toggle();
        }
        Toggle();
        SendMessage(hwnd, 0x106, (IntPtr)'s', (IntPtr)1);
        foreach (char c in "team")
            SendMessage(hwnd, 0x102, (IntPtr)c, (IntPtr)1);
        samples.Add("rapid-reopen=" + (panel.IsVisible && box.Text == "steam"));
        panel.Hide();
        MeasureReveal();
        File.WriteAllLines(Path.Combine(data, "wake-test.txt"), samples);
    }
}

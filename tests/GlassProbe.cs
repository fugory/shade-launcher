using System.Linq;
using Key = System.Windows.Input.Key;
using Mods = System.Windows.Input.ModifierKeys;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;
using W = System.Windows;
using M = System.Windows.Media;

// Test-only entry point compiled beside the product sources with /main:Probe.
// It never registers global hotkeys. All output goes to the directory given
// on the command line so a baseline can be kept next to a candidate.
partial class Shade
{
    static void GP_Wait(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (s, e) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    sealed class GP_Frame
    {
        public double ms;
        public Bitmap bitmap;
        public int winTop, winBottom;
    }

    static void GP_StartCapture(Stopwatch clock, ManualResetEventSlim gate, Rectangle region,
                                int durationMs, List<GP_Frame> frames, IntPtr hwnd, out Thread thread)
    {
        thread = new Thread(() =>
        {
            gate.Wait();
            using (var canvas = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb))
            {
                while (clock.ElapsedMilliseconds < durationMs)
                {
                    using (var g = Graphics.FromImage(canvas))
                        g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
                    WinRect wr;
                    GetWindowRect(hwnd, out wr);
                    frames.Add(new GP_Frame
                    {
                        ms = clock.Elapsed.TotalMilliseconds,
                        bitmap = (Bitmap)canvas.Clone(),
                        winTop = wr.Top,
                        winBottom = wr.Bottom
                    });
                    Thread.Sleep(1);
                }
            }
        });
        thread.IsBackground = true;
        thread.Start();
    }

    static void GP_SaveFrames(string dir, string prefix, List<GP_Frame> frames,
                              List<string> timeline, Rectangle region)
    {
        using (var csv = new StreamWriter(Path.Combine(dir, prefix + "-frames.csv")))
        {
            csv.WriteLine("index,ms,file,winTop,winBottom");
            for (int i = 0; i < frames.Count; i++)
            {
                string name = prefix + "-" + i.ToString("000") + ".png";
                frames[i].bitmap.Save(Path.Combine(dir, name), ImageFormat.Png);
                csv.WriteLine(i + "," + frames[i].ms.ToString("F1") + "," + name + "," +
                              frames[i].winTop + "," + frames[i].winBottom);
                frames[i].bitmap.Dispose();
            }
        }
        File.WriteAllLines(Path.Combine(dir, prefix + "-wpf.csv"), timeline);
        File.WriteAllText(Path.Combine(dir, prefix + "-region.txt"),
            region.Left + "," + region.Top + "," + region.Width + "," + region.Height);
    }

    sealed class GlassBackdrop : Form
    {
        public string mode = "white";
        public int splitX;
        public int lineX = -1, lineY = -1;
        public GlassBackdrop()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Bounds = GP_Strip();
            BackColor = Color.White;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var b = ClientRectangle;
            if (mode == "plain")
            {
                g.Clear(Color.FromArgb(splitX, splitX, splitX));
                return;
            }
            if (mode == "print")
            {
                g.Clear(Color.FromArgb(29, 30, 34));
                using (var font = new Font("Segoe UI", 12f))
                    for (int y = 0; y < b.Height; y += 24)
                        for (int x = 0; x < b.Width; x += 344)
                            g.DrawString("June 18   Plan the next design review", font, Brushes.White, x, y);
                return;
            }
            if (mode == "fabric")
            {
                g.Clear(Color.FromArgb(27, 27, 27));
                for (int x = 0; x < b.Width; x += 6)
                    g.FillRectangle(Brushes.White, x, 0, 1, b.Height);
                return;
            }
            if (mode == "swatches")
            {
                Color[] swatches = { Color.FromArgb(248, 126, 74), Color.FromArgb(64, 168, 186),
                                     Color.FromArgb(120, 92, 190), Color.FromArgb(240, 202, 85) };
                for (int x = 0; x < b.Width; x += 160)
                    using (var brush = new SolidBrush(swatches[(x / 160) % 4]))
                        g.FillRectangle(brush, x, 0, 160, b.Height);
                return;
            }
            if (mode == "diagonal" || mode == "leftStripe")
            {
                g.Clear(Color.FromArgb(30, 38, 60));
                using (var brush = new SolidBrush(Color.FromArgb(239, 178, 93)))
                    for (int x = 0; x < b.Width + b.Height; x += 252)
                        g.FillPolygon(brush, new[] { new Point(x,0), new Point(x+112,0),
                            new Point(x+112-b.Height,b.Height), new Point(x-b.Height,b.Height) });
                if (mode == "leftStripe")
                    using (var brush = new SolidBrush(Color.FromArgb(splitX, splitX, splitX)))
                        g.FillRectangle(brush, b.Width/2 - 474, 0, b.Width, b.Height);
                return;
            }
            if (mode == "material")
            {
                g.Clear(lineX == 1 ? Color.White : Color.FromArgb(24, 24, 24));
                g.FillRectangle(lineX == 1 ? Brushes.Black : Brushes.White, splitX, 0, b.Width, b.Height);
                return;
            }
            if (mode == "calibrate")
            {
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.Red, lineX, 0, b.Width - lineX, lineY);
                g.FillRectangle(Brushes.Lime, 0, lineY, lineX, b.Height - lineY);
                g.FillRectangle(Brushes.Yellow, lineX, lineY, b.Width - lineX, b.Height - lineY);
                return;
            }
            if (mode == "stripes")
            {
                var colors = new[] { Color.Red, Color.Lime, Color.Blue };
                for (int x = 0; x < b.Width; x += 96)
                    using (var brush = new SolidBrush(colors[(x / 96) % 3]))
                        g.FillRectangle(brush, x, 0, 96, b.Height);
                return;
            }
            if (mode == "bars")
            {
                // Horizontal colour bars make any vertical stretching of the
                // blurred backdrop unmistakable and measurable.
                Color[] colors =
                {
                    Color.FromArgb(232, 70, 72), Color.FromArgb(245, 176, 60),
                    Color.FromArgb(236, 220, 96), Color.FromArgb(68, 170, 112),
                    Color.FromArgb(62, 116, 196), Color.FromArgb(130, 86, 180)
                };
                int barH = Math.Max(18, b.Height / 12);
                for (int y = 0, i = 0; y < b.Height; y += barH, i++)
                    using (var brush = new SolidBrush(colors[i % colors.Length]))
                        g.FillRectangle(brush, 0, y, b.Width, barH);
                using (var ink = new SolidBrush(Color.FromArgb(22, 24, 28)))
                    for (int x = 120; x < b.Width; x += 240)
                        g.FillRectangle(ink, x, 0, 2, b.Height);
                return;
            }
            if (mode == "mixed")
            {
                // Dark left / bright right. splitX is in client coordinates.
                g.Clear(Color.FromArgb(24, 25, 30));
                using (var light = new SolidBrush(Color.FromArgb(238, 240, 245)))
                    g.FillRectangle(light, Math.Max(0, splitX), 0, Math.Max(0, b.Width - splitX), b.Height);
                return;
            }
            if (mode == "dark")
            {
                g.Clear(Color.FromArgb(24, 26, 31));
                DrawRows(g, b, Color.FromArgb(72, 78, 88), 130);
            }
            else if (mode == "split")
            {
                g.Clear(Color.White);
                using (var dark = new SolidBrush(Color.FromArgb(24, 26, 31)))
                    g.FillRectangle(dark, splitX, 0, b.Width - splitX, b.Height);
                DrawRows(g, new Rectangle(0, 0, splitX, b.Height), Color.FromArgb(28, 30, 34), 130);
                DrawRows(g, new Rectangle(splitX, 0, b.Width - splitX, b.Height), Color.FromArgb(92, 98, 108), 130);
            }
            else if (mode == "blue")
            {
                g.Clear(Color.White);
                using (var blue = new SolidBrush(Color.FromArgb(38, 104, 214)))
                    g.FillRectangle(blue, splitX, 0, b.Width - splitX, b.Height);
            }
            else if (mode == "wallpaper")
            {
                using (var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(
                           b, Color.FromArgb(238, 92, 70), Color.FromArgb(45, 70, 160), 28f))
                    g.FillRectangle(gradient, b);
                using (var glow = new SolidBrush(Color.FromArgb(80, 255, 214, 120)))
                    g.FillEllipse(glow, b.Width / 2 - 260, 80, 620, 420);
                DrawRows(g, b, Color.FromArgb(250, 244, 232), 140);
            }
            else
            {
                g.Clear(Color.White);
                DrawRows(g, b, Color.FromArgb(25, 27, 30), 130);
            }
            if (lineX >= 0)
            {
                using (var pen = new Pen(Color.Black, 3f)) g.DrawLine(pen, lineX, 0, lineX, b.Height);
            }
            if (lineY >= 0)
            {
                using (var pen = new Pen(Color.Black, 3f)) g.DrawLine(pen, 0, lineY, b.Width, lineY);
            }
            if (mode == "split")
            {
                using (var edge = new Pen(Color.White, 1f)) g.DrawLine(edge, splitX, 0, splitX, b.Height);
            }
        }
        static void DrawRows(Graphics g, Rectangle area, Color color, int gap)
        {
            using (var brush = new SolidBrush(color))
            using (var font = new Font("Segoe UI", 15f))
            {
                for (int y = 40; y < area.Height; y += gap)
                {
                    // Straight rules as well as word-like blocks; the lines are
                    // useful for judging refraction and the rows for shadow depth.
                    g.FillRectangle(brush, area.Left + 40, y, Math.Min(520, area.Width - 80), 2);
                    g.DrawString("The quick brown fox jumps over the lazy dog 0123456789", font, brush,
                                 area.Left + 40, y + 14);
                    g.DrawString("Rhythm and light travel together through the rounded edge", font, brush,
                                 area.Left + 40, y + gap / 2 + 6);
                }
            }
        }
    }

    public static void RunGlassProbe(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        string mode = args.Length > 0 ? args[0] : "wake";
        string dir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "ShadeGlassProbe");
        Directory.CreateDirectory(dir);
        using (var bg = new GlassBackdrop())
        using (var test = new Shade(true))
        {
            test.motion = Motion.On;
            if (args.Length > 2 && (args[2] == "noshadow" || args[2] == "nomargin"))
                foreach (string name in new[] { "ShadowFar", "ShadowNear" })
                {
                    var shadow = test.panel.FindName(name) as System.Windows.Controls.Border;
                    if (shadow != null)
                    {
                        shadow.Effect = null;
                        shadow.Visibility = W.Visibility.Collapsed;
                    }
                }
            if (args.Length > 2 && args[2] == "nomargin")
            {
                gpNoMargin = true;
                test.surface.Margin = new W.Thickness(0);
            }
            if (args.Length > 2 && (args[2] == "noclick" || args[2] == "notimers"))
                test.clickThroughEnabled = false;
            if (args.Length > 2 && args[2] == "notimers")
                gpStopClickTimer = true;
            if (mode != "hitx")
            {
                bg.Show();
                bg.Activate();
                GP_Wait(300);
            }
            test.gpBurst = mode == "reopen" || mode == "optics" || mode == "theme" || mode == "material" || mode == "calibrate" || mode == "burst" || mode == "alt";
            if (test.gpBurst || mode == "results" || mode == "continuity" || mode == "keyboard" || mode == "caret")
                test.panel.MaxHeight = (GP_Strip().Height - 8) / test.dpi;
            test.PreparePanel();
            test.Place();
            GP_Wait(250);
            if (mode == "wake") RunWakeCapture(test, bg, dir, args.Length > 2 ? args[2] : "");
            else if (mode == "shots") RunStaticShots(test, bg, dir);
            else if (mode == "corner") RunCornerShots(test, bg, dir);
            else if (mode == "hit") RunHitTest(test, bg, dir);
            else if (mode == "hitx") RunHitExternal(test, dir);
            else if (mode == "drag") RunDragProbe(test, bg, dir);
            else if (mode == "expand") RunExpandCapture(test, bg, dir);
            else if (mode == "reopen") RunReopenProbe(test, bg, dir);
            else if (mode == "optics") RunOpticsProbe(test, bg, dir);
            else if (mode == "material") RunMaterialProbe(test, bg, dir);
            else if (mode == "calibrate") RunCalibration(test, bg, dir);
            else if (mode == "results") RunResultsProbe(test, bg, dir);
            else if (mode == "alt") RunAltReleaseProbe(test, dir);
            else if (mode == "burst") RunBurstProbe(test, bg, dir);
            else if (mode == "continuity") RunContinuityProbe(test, dir);
            else if (mode == "keyboard") RunKeyboardProbe(test, dir);
            else if (mode == "caret") RunCaretProbe(test, bg, dir);
            else if (mode == "theme") RunThemeProbe(test, bg, dir);
            else throw new ArgumentException("unknown mode " + mode);
            test.panel.Hide();
        }
    }

    // Keep every automated capture inside the top 20% of the working area so
    // the test never covers the rest of the desktop.
    static Rectangle GP_Strip()
    {
        var area = Screen.PrimaryScreen.WorkingArea;
        int height = Math.Max(1, (int)Math.Round(area.Height * .20));
        return new Rectangle(area.Left, area.Top, area.Width, height);
    }

    static Rectangle GP_Region(Shade test)
    {
        var area = GP_Strip();
        int bodyW = (int)Math.Ceiling(845 * test.scale);
        int bodyH = (int)Math.Ceiling(260 * test.scale);
        int left = (int)Math.Round(test.panel.Left * test.dpi);
        int top = (int)Math.Round(test.panel.Top * test.dpi);
        int pad = (int)Math.Ceiling(72 * test.dpi);
        int x = Math.Max(area.Left, left - pad), y = Math.Max(area.Top, top - pad);
        int right = Math.Min(area.Right, left + bodyW + 96 + pad);
        int bottom = Math.Min(area.Bottom, top + bodyH + 96 + pad);
        return Rectangle.FromLTRB(x, y, right, bottom);
    }
    static bool gpNoMargin;
    static bool gpStopClickTimer;

    static void GP_Record(Shade test, GlassBackdrop bg, string dir, string name, Action trigger, int durationMs)
    {
        var region = GP_Region(test);
        var frames = new List<GP_Frame>();
        var timeline = new List<string>
        {
            "ms,scale,visible,height,backdrop,left,top,width,screenTop,winTop,winBottom,headerY,surfaceY"
        };
        var clock = new Stopwatch();
        var gate = new ManualResetEventSlim(false);
        EventHandler onRender = (s, e) =>
        {
            if (clock.IsRunning)
            {
                WinRect wr;
                GetWindowRect(test.hwnd, out wr);
                timeline.Add(clock.Elapsed.TotalMilliseconds.ToString("F1") + "," +
                             test.reveal.ScaleX.ToString("F4") + "," + (test.panel.IsVisible ? "1" : "0") + "," +
                             test.panel.ActualHeight.ToString("F1") + "," +
                             (test.reader.Pixels == null ? "none" : "ok") + "," +
                             test.panel.Left.ToString("F3") + "," + test.panel.Top.ToString("F3") + "," +
                             test.panel.ActualWidth.ToString("F3") + "," +
                             test.panel.PointToScreen(new W.Point(0, 0)).Y.ToString("F2") + "," +
                             wr.Top + "," + wr.Bottom + "," +
                             ((W.FrameworkElement)test.panel.FindName("Header")).PointToScreen(new W.Point(0, 0)).Y.ToString("F2") + "," +
                             ((W.FrameworkElement)test.panel.FindName("Surface")).PointToScreen(new W.Point(0, 0)).Y.ToString("F2"));
            }
        };
        Thread capture;
        GP_StartCapture(clock, gate, region, durationMs, frames, test.hwnd, out capture);
        M.CompositionTarget.Rendering += onRender;
        clock.Start();
        gate.Set();
        trigger();
        GP_Wait(durationMs + 150);
        M.CompositionTarget.Rendering -= onRender;
        clock.Stop();
        capture.Join(2000);
        GP_SaveFrames(dir, name, frames, timeline, region);
    }

    static void RunWakeCapture(Shade test, GlassBackdrop bg, string dir, string variant)
    {
        if (variant == "firsttype")
        {
            // First visible show after the opaque-0 pre-warm: type at once.
            GP_Record(test, bg, dir, "first-type", () =>
            {
                test.Toggle();
                SendMessage(test.hwnd, 0x102, (IntPtr)'s', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'t', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'e', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'a', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'m', (IntPtr)1);
            }, 600);
            test.HidePanel();
            GP_Wait(150);
            GP_Record(test, bg, dir, "second-type", () =>
            {
                test.Toggle();
                SendMessage(test.hwnd, 0x102, (IntPtr)'s', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'t', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'e', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'a', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'m', (IntPtr)1);
            }, 600);
            File.WriteAllText(Path.Combine(dir, "firsttype-input.txt"),
                              "text=" + test.box.Text + " focus=" + test.box.IsKeyboardFocused +
                              " visible=" + test.panel.IsVisible);
            test.HidePanel();
            return;
        }
        if (variant == "clearhide")
        {
            // Hypothesis: the first frame after Show is the layered window's
            // last presented surface. Hide only after an invisible frame was
            // rendered, so the cached surface has alpha zero.
            test.Toggle();
            SendMessage(test.hwnd, 0x102, (IntPtr)'s', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'t', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'e', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'a', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'m', (IntPtr)1);
            GP_Wait(500);
            test.panel.Opacity = 0;
            GP_Wait(60);
            test.panel.Hide();
            test.panel.Opacity = 1;
            GP_Wait(400);
            GP_Record(test, bg, dir, "after-clear-type", () =>
            {
                test.Toggle();
                SendMessage(test.hwnd, 0x102, (IntPtr)'c', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'m', (IntPtr)1);
                SendMessage(test.hwnd, 0x102, (IntPtr)'d', (IntPtr)1);
            }, 600);
            test.HidePanel();
            return;
        }
        // First wake after the same pre-warm the resident application performs.
        GP_Record(test, bg, dir, "first-wake", () => test.Toggle(), 600);
        test.HidePanel();
        GP_Wait(150);

        // A normal reopen after the panel has fully settled and hidden.
        GP_Record(test, bg, dir, "reopen", () => test.Toggle(), 600);
        test.HidePanel();
        GP_Wait(150);

        // Reopen while the previous reveal is still running.
        test.Toggle();
        GP_Wait(70);
        test.HidePanel();
        GP_Wait(45);
        GP_Record(test, bg, dir, "rapid-reopen", () => test.Toggle(), 600);
        test.HidePanel();
        GP_Wait(150);

        // Wake and type at once: the first character makes the result area grow.
        GP_Record(test, bg, dir, "wake-type", () =>
        {
            test.Toggle();
            SendMessage(test.hwnd, 0x102, (IntPtr)'s', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'t', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'e', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'a', (IntPtr)1);
            SendMessage(test.hwnd, 0x102, (IntPtr)'m', (IntPtr)1);
        }, 600);
        File.WriteAllText(Path.Combine(dir, "wake-type-input.txt"), "text=" + test.box.Text + " focus=" +
                          test.box.IsKeyboardFocused + " visible=" + test.panel.IsVisible + " systemAnimation=" +
                          W.SystemParameters.ClientAreaAnimation + " choice=" + test.motion);
        File.WriteAllText(Path.Combine(dir, "metrics.txt"),
                          "dpi=" + test.dpi + " scale=" + test.scale + "\n" +
                          "panel ActualWidth=" + test.panel.ActualWidth + " ActualHeight=" + test.panel.ActualHeight + "\n" +
                          "surface Width=" + test.surface.Width + " Height=" + test.surface.Height +
                          " ActualWidth=" + test.surface.ActualWidth + " ActualHeight=" + test.surface.ActualHeight +
                          " RenderSize=" + test.surface.RenderSize + " DesiredSize=" + test.surface.DesiredSize + "\n" +
                          "surface point(0,0)=" + test.surface.PointToScreen(new W.Point(0, 0)) +
                          " point(Actual)=" + test.surface.PointToScreen(new W.Point(test.surface.ActualWidth, test.surface.ActualHeight)) + "\n" +
                          "panel Left=" + test.panel.Left + " Top=" + test.panel.Top + " origin=" + test.surface.RenderTransformOrigin +
                          " body px origin=" + (test.panel.Left * test.dpi) + "," + (test.panel.Top * test.dpi) + "\n" +
                          "panel width px=" + (test.panel.ActualWidth * test.dpi) + " height px=" + (test.panel.ActualHeight * test.dpi));
        test.HidePanel();
        GP_Wait(150);

        // Motion mode off must arrive at the stable state directly.
        test.motion = Motion.Off;
        GP_Record(test, bg, dir, "motion-off", () => test.Toggle(), 600);
        File.WriteAllText(Path.Combine(dir, "motion-off-state.txt"),
                          "scale=" + test.reveal.ScaleX.ToString("F3") + " visible=" + test.panel.IsVisible);
        test.HidePanel();
        test.motion = Motion.On;
        GP_Wait(150);
    }

    static void RunStaticShots(Shade test, GlassBackdrop bg, string dir)
    {
        // Static screenshots are captured from the real desktop composition, not
        // from a WPF RenderTargetBitmap, so shadows, alpha edges and the backdrop
        // are what the user actually sees.
        string[] modes = { "white", "dark", "split", "wallpaper" };
        foreach (string mode in modes)
        {
            bg.mode = mode;
            var b = Screen.PrimaryScreen.WorkingArea;
            bg.splitX = b.Left + b.Width / 2;
            bg.lineX = (int)(test.panel.Left * test.dpi) + 400;
            bg.Invalidate();
            GP_Wait(150);
            test.Place();
            test.panel.Left = (b.Left + (b.Width - 845 * test.scale) / 2) / test.dpi -
                              ShadowPadLeft;
            test.panel.Top = (b.Top + 32) / test.dpi -
                             ShadowPadTop;
            test.PrepareAppearance();
            test.ShowQuery();
            test.StartAppearance();
            GP_Wait(450);
            foreach (bool on in new[] { true, false })
            {
                if (test.lenses != on) test.ToggleLenses();
                GP_Wait(180);
                var region = GP_Region(test);
                // Include the whole visible body area for the wider result state.
                using (var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bitmap))
                        g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
                    bitmap.Save(Path.Combine(dir, "static-" + mode + (on ? "-f6on" : "-f6off") + ".png"),
                                ImageFormat.Png);
                }
                if (mode == "dark" && !on)
                {
                    foreach (string canvasName in new[] { "RimLight", "Lenses" })
                    {
                        var layer = test.panel.FindName(canvasName) as System.Windows.Controls.Canvas;
                        if (layer == null) continue;
                        for (int li = 0; li < layer.Children.Count; li++)
                        {
                            var image = layer.Children[li] as System.Windows.Controls.Image;
                            var source = image == null ? null : image.Source as M.Imaging.BitmapSource;
                            if (source == null) continue;
                            var encoder = new M.Imaging.PngBitmapEncoder();
                            encoder.Frames.Add(M.Imaging.BitmapFrame.Create(source));
                            using (var stream = File.Create(Path.Combine(dir, canvasName + "-" + li + ".png")))
                                encoder.Save(stream);
                        }
                    }
                }
            }
            if (test.lenses != true) test.ToggleLenses();
            // Expanded state used by the user's screenshot: keep the same
            // window position and results area so the top sheen and lower
            // depth shade can be compared with the real running panel.
            test.box.Text = "steam";
            GP_Wait(450);
            foreach (bool on in new[] { true, false })
            {
                if (test.lenses != on) test.ToggleLenses();
                GP_Wait(180);
                var region = GP_Region(test);
                using (var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bitmap))
                        g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
                    bitmap.Save(Path.Combine(dir, "static-" + mode + "-expanded" +
                                            (on ? "-f6on" : "-f6off") + ".png"), ImageFormat.Png);
                }
            }
            if (test.lenses != true) test.ToggleLenses();
            test.box.Clear();
            GP_Wait(150);
            test.HidePanel();
            GP_Wait(150);
        }
        File.WriteAllText(Path.Combine(dir, "static-state.txt"),
                          "scale=" + test.scale + " dpi=" + test.dpi + " width=" + test.panel.ActualWidth +
                          " height=" + test.panel.ActualHeight + " systemAnimation=" +
                          W.SystemParameters.ClientAreaAnimation + " choice=" + test.motion);
    }

    static void GP_ShowBody(Shade test, int bodyX, int bodyY)
    {
        test.HidePanel();
        GP_Wait(120);
        test.Place();
        test.panel.Left = (bodyX - ShadowPadLeft * test.dpi) / test.dpi;
        test.panel.Top = (bodyY - ShadowPadTop * test.dpi) / test.dpi;
        test.PrepareAppearance();
        test.ShowQuery();
        test.StartAppearance();
        GP_Wait(450);
    }

    static void GP_Capture(Shade test, string path)
    {
        var region = GP_Region(test);
        using (var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bitmap))
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            bitmap.Save(path, ImageFormat.Png);
        }
    }

    static void RunCornerShots(Shade test, GlassBackdrop bg, string dir)
    {
        var b = Screen.PrimaryScreen.WorkingArea;
        int bodyX = b.Left + (b.Width - (int)Math.Ceiling(845 * test.scale)) / 2;
        int bodyY = b.Top + 32;
        string[] cases = { "vline", "hline", "blue", "split" };
        foreach (string kind in cases)
        {
            bg.mode = kind == "blue" ? "blue" : kind == "split" ? "split" : "white";
            bg.lineX = -1;
            bg.lineY = -1;
            bg.splitX = kind == "blue" || kind == "split" ? bodyX + 10 : 0;
            if (kind == "vline") bg.lineX = bodyX + 10;
            if (kind == "hline") bg.lineY = bodyY + 10;
            bg.Invalidate();
            GP_Wait(150);
            GP_ShowBody(test, bodyX, bodyY);
            if (kind == "vline") bg.lineX = bodyX + 10;
            if (kind == "hline") bg.lineY = bodyY + 10;
            bg.Invalidate();
            GP_Wait(200);
            foreach (bool on in new[] { true, false })
            {
                if (test.lenses != on)
                    test.ToggleLenses();
                GP_Wait(200);
                GP_Capture(test, Path.Combine(dir, "corner-" + kind + (on ? "-f6on" : "-f6off") + ".png"));
            }
            if (!test.lenses)
                test.ToggleLenses();
        }
        File.WriteAllText(Path.Combine(dir, "corner-body.txt"), bodyX + "," + bodyY + "," +
                          (int)Math.Round(test.scale * 845) + "," + (int)Math.Round(test.scale * 80.6));
        test.HidePanel();
        GP_Wait(120);
    }

    [DllImport("user32.dll")]
    static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [StructLayout(LayoutKind.Sequential)]
    struct WinRect
    {
        public int Left, Top, Right, Bottom;
    }
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out WinRect rect);
    static void GP_Click(int x, int y)
    {
        SetCursorPos(x, y);
        // Pump the dispatcher between the move and the press, like a real
        // pointer move does: the hit-test style follows the cursor.
        GP_Wait(80);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        GP_Wait(50);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        GP_Wait(160);
        Application.DoEvents();
        GP_Wait(120);
    }

    static void RunHitTest(Shade test, GlassBackdrop bg, string dir)
    {
        var b = Screen.PrimaryScreen.WorkingArea;
        int bodyX = b.Left + (b.Width - (int)Math.Ceiling(845 * test.scale)) / 2;
        int bodyY = b.Top + 32;
        bg.mode = "white";
        bg.lineX = bg.lineY = -1;
        bg.splitX = 0;
        bg.Controls.Clear();
        var top = new Button { Text = "TOP", Bounds = new Rectangle(bodyX + 300, bodyY - 24, 120, 20) };
        var bottom = new Button { Text = "BOTTOM", Bounds = new Rectangle(bodyX + 460, bodyY + 92, 120, 20) };
        int topClicks = 0, bottomClicks = 0;
        top.Click += (s, e) => topClicks++;
        bottom.Click += (s, e) => bottomClicks++;
        bg.Controls.Add(top);
        bg.Controls.Add(bottom);
        bg.Invalidate();
        GP_Wait(150);
        var log = new List<string>();
        int oldX = Cursor.Position.X, oldY = Cursor.Position.Y;
        try
        {
            GP_ShowBody(test, bodyX, bodyY);
            int before = topClicks;
            GP_Click(bodyX + 350, bodyY - 14);
            log.Add("paddingTopPassThrough=" + (topClicks == before + 1) + " clicks=" + topClicks +
                    " panelWanted=" + test.panelWanted + " visible=" + test.panel.IsVisible);

            GP_ShowBody(test, bodyX, bodyY);
            before = bottomClicks;
            GP_Click(bodyX + 510, bodyY + 100);
            log.Add("paddingBottomPassThrough=" + (bottomClicks == before + 1) + " clicks=" + bottomClicks +
                    " panelWanted=" + test.panelWanted + " visible=" + test.panel.IsVisible);

            GP_ShowBody(test, bodyX, bodyY);
            before = topClicks + bottomClicks;
            GP_Click(bodyX + 350, bodyY + 40);
            log.Add("bodyStaysOnPanel=" + (topClicks + bottomClicks == before) + " panelWanted=" +
                    test.panelWanted + " active=" + test.panel.IsActive);

            // Control: with the panel hidden the same button must still work.
            test.HidePanel();
            GP_Wait(250);
            before = topClicks;
            GP_Click(bodyX + 350, bodyY - 14);
            log.Add("buttonControl=" + (topClicks == before + 1) + " clicks=" + topClicks);
        }
        finally
        {
            Cursor.Position = new Point(oldX, oldY);
            test.HidePanel();
            bg.Controls.Clear();
        }
        File.WriteAllLines(Path.Combine(dir, "hit.txt"), log);
    }

    static void RunHitExternal(Shade test, string dir)
    {
        var b = Screen.PrimaryScreen.WorkingArea;
        int bodyX = b.Left + (b.Width - (int)Math.Ceiling(845 * test.scale)) / 2;
        int bodyY = b.Top + 32;
        string log = Path.Combine(dir, "hitx-clicks.txt");
        string ready = Path.Combine(dir, "hitx-ready.txt");
        File.Delete(log);
        File.Delete(ready);
        string fixture = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HitFixture.exe");
        Process child = Process.Start(new ProcessStartInfo(fixture,
            bodyX + " " + bodyY + " " + test.dpi.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            " \"" + log + "\" \"" + ready + "\"") { UseShellExecute = false });
        try
        {
            var clock = Stopwatch.StartNew();
            while (!File.Exists(ready) && clock.ElapsedMilliseconds < 5000)
                GP_Wait(50);
            GP_Wait(300);
            var lines = new List<string>();
            Func<string> clicked = () => File.Exists(log) ? File.ReadAllText(log).Trim() : "";
            int oldX = Cursor.Position.X, oldY = Cursor.Position.Y;
            try
            {
                GP_ShowBody(test, bodyX, bodyY);
                GP_Click(bodyX + 350, bodyY - 14);
                lines.Add("externalPaddingTop=" + (clicked() == "top") + " log=[" + clicked() + "] wanted=" +
                          test.panelWanted + " visible=" + test.panel.IsVisible);
                GP_ShowBody(test, bodyX, bodyY);
                GP_Click(bodyX + 510, bodyY + 100);
                lines.Add("externalPaddingBottom=" + (clicked() == "top\nbottom") + " log=[" +
                          clicked().Replace("\n", ",") + "] wanted=" + test.panelWanted + " visible=" +
                          test.panel.IsVisible);
                GP_ShowBody(test, bodyX, bodyY);
                GP_Click(bodyX + 350, bodyY + 40);
                lines.Add("externalBodyStaysOnPanel=" + (clicked() == "top\nbottom") + " log=[" +
                          clicked().Replace("\n", ",") + "] wanted=" + test.panelWanted);
                test.HidePanel();
                GP_Wait(250);
                GP_Click(bodyX + 350, bodyY - 14);
                lines.Add("externalControl=" + (clicked() == "top\nbottom\ntop") + " log=[" +
                          clicked().Replace("\n", ",") + "]");
            }
            finally
            {
                Cursor.Position = new Point(oldX, oldY);
                test.HidePanel();
                GP_Wait(150);
            }
            File.WriteAllLines(Path.Combine(dir, "hitx.txt"), lines);
        }
        finally
        {
            try { child.Kill(); child.WaitForExit(1000); } catch { }
        }
    }

    static void RunDragProbe(Shade test, GlassBackdrop bg, string dir)
    {
        var screen = Screen.PrimaryScreen.WorkingArea;
        bg.Bounds = new Rectangle(screen.Left + 12, screen.Top + 12, screen.Width - 24, 250);
        int bodyX = screen.Left + 22, bodyY = screen.Top + 57;
        var lines = new List<string>();
        var lensFailSamples = new List<string>();
        bg.mode = "stripes";
        bg.lineX = bg.lineY = -1;
        bg.Invalidate();
        GP_Wait(200);
        bool[] order = { true, false, false, true, true, false };
        for (int trial = 0; trial < order.Length; trial++)
        {
            bool enable = order[trial];
            if (test.lenses != enable)
                test.ToggleLenses();
            GP_ShowBody(test, bodyX, bodyY);
            if (test.lenses != enable)
                test.ToggleLenses();
            GP_Wait(180);
            bool themeLightAtStart = test.LightTheme;
            if (gpStopClickTimer)
                test.clickTimer.Stop();
            var origin = test.BodyOriginPx();
            var start = new Point(origin.X + 60, origin.Y + 22);
            test.BeginPanelDrag(start);
            if (!test.panelDragging)
            {
                lines.Add("trial=" + (trial + 1) + " lens=" + (enable ? "on" : "off") +
                          " captureFailed");
                test.HidePanel();
                GP_Wait(120);
                continue;
            }
            var clock = Stopwatch.StartNew();
            var gaps = new List<double>();
            double last = 0;
            int maxError = 0, wrong = 0, colors = 0, lensWrong = 0, lensChecks = 0, updates = 0;
            int span = Math.Min(gpNoMargin ? 380 : 480, screen.Width - bodyX - 60 -
                                                                   (int)Math.Ceiling(845 * test.scale));
            var pointer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(4) };
            pointer.Tick += (s, e) =>
            {
                int phase = (int)clock.ElapsedMilliseconds % 400;
                test.latestPointer = new Point(start.X + Math.Max(0, span) * (200 - Math.Abs(phase - 200)) / 200,
                                               start.Y);
                updates++;
            };
            EventHandler frame = (s, e) =>
            {
                double now = clock.Elapsed.TotalMilliseconds;
                if (last != 0)
                    gaps.Add(now - last);
                last = now;
                var pos = test.BodyOriginPx();
                maxError = Math.Max(maxError, Math.Abs(pos.X + 60 - test.latestPointer.X));
                int bodyLeft = pos.X, sampleAbs = bodyLeft + 260;
                var pix = test.reader.Pixels;
                if (!gpNoMargin && pix != null && sampleAbs % 96 > 10 && sampleAbs % 96 < 86)
                {
                    int k = (40 + test.backdropMargin) * test.reader.Stride +
                            (260 + test.backdropMargin) * 4, expected = 2 - (sampleAbs / 96) % 3;
                    if (pix[k + expected] < 225)
                        wrong++;
                    colors++;
                }
                double cornerPx = Math.Min(test.cornerRadiusDip * test.scale, 100000);
                int probeLocal = (int)Math.Round(cornerPx - (cornerPx - 3 * test.scale) / Math.Sqrt(2));
                int lensAbs = bodyLeft + probeLocal;
                if (!gpNoMargin && test.lenses && lensAbs % 96 > 22 && lensAbs % 96 < 74)
                {
                    var im = (M.Imaging.BitmapSource)test.corners[0].Source;
                    if (im != null && im.PixelWidth > probeLocal && im.PixelHeight > probeLocal)
                    {
                        var arr = new byte[im.PixelWidth * im.PixelHeight * 4];
                        im.CopyPixels(arr, im.PixelWidth * 4, 0);
                        int best = (probeLocal * im.PixelWidth + probeLocal) * 4;
                        int expected = 2 - (lensAbs / 96) % 3;
                        int peak = Math.Max(arr[best], Math.Max(arr[best + 1], arr[best + 2]));
                        // In the dark theme the cover is deliberately dark, so
                        // a fixed per-channel threshold rejects valid coloured
                        // refraction samples (the expected stripe can be off by
                        // one near a corner due to optical displacement).
                        if (arr[best + 3] == 0 || peak < (test.LightTheme ? 40 : 32))
                        {
                            lensWrong++;
                            if (lensFailSamples.Count < 12)
                                lensFailSamples.Add("trial=" + (trial + 1) + " a=" + arr[best + 3] +
                                                    " rgba=" + arr[best] + "," + arr[best + 1] + "," +
                                                    arr[best + 2] + "," + arr[best + 3] +
                                                    " exp=" + expected + " probe=" + probeLocal +
                                                    " theme=" + test.LightTheme + " lensAbs=" + lensAbs);
                        }
                        lensChecks++;
                    }
                }
            };
            var stop = new CancellationTokenSource();
            int sy = bodyY + 38;
            var visible = System.Threading.Tasks.Task.Run(() =>
            {
                var intervals = new List<double>();
                double prev = 0;
                int old = -1;
                using (var bmp = new Bitmap(550, 1))
                using (var g = Graphics.FromImage(bmp))
                {
                    while (!stop.IsCancellationRequested)
                    {
                        g.CopyFromScreen(screen.Left + 12, sy, 0, 0, bmp.Size);
                        int edge = 0;
                        while (edge < 540)
                        {
                            var c = bmp.GetPixel(edge, 0);
                            if (Math.Max(c.R, Math.Max(c.G, c.B)) < 175)
                                break;
                            edge++;
                        }
                        if (edge != old)
                        {
                            double stamp = clock.Elapsed.TotalMilliseconds;
                            if (prev > 0)
                                intervals.Add(stamp - prev);
                            prev = stamp;
                            old = edge;
                        }
                        Thread.Sleep(2);
                    }
                }
                return intervals;
            });
            pointer.Start();
            M.CompositionTarget.Rendering += frame;
            GP_Wait(2500);
            pointer.Stop();
            M.CompositionTarget.Rendering -= frame;
            test.MoveToPointer();
            test.EndPanelDrag();
            gaps.Sort();
            string med = gaps.Count > 0 ? gaps[gaps.Count / 2].ToString("F1") : "-";
            string p95 = gaps.Count > 0 ? gaps[gaps.Count * 95 / 100].ToString("F1") : "-";
            string max = gaps.Count > 0 ? gaps[gaps.Count - 1].ToString("F1") : "-";
            lines.Add("trial=" + (trial + 1) + " lens=" + (enable ? "on" : "off") + " updates=" + updates +
                      " frames=" + gaps.Count + " maxPositionError=" + maxError + " p50ms=" + med + " p95ms=" + p95 +
                      " maxms=" + max + " wrongBackground=" + wrong + "/" + colors + " wrongLens=" + lensWrong + "/" +
                      lensChecks + " themeStart=" + themeLightAtStart + " themeEnd=" + test.LightTheme);
            stop.Cancel();
            var screenGaps = visible.Result;
            screenGaps.Sort();
            string sMed = screenGaps.Count > 0 ? screenGaps[screenGaps.Count / 2].ToString("F1") : "-";
            string s95 = screenGaps.Count > 0 ? screenGaps[screenGaps.Count * 95 / 100].ToString("F1") : "-";
            lines.Add("  screen lens=" + (enable ? "on" : "off") + " visibleMoves=" + screenGaps.Count +
                      " median=" + sMed + " p95=" + s95);
            test.HidePanel();
            GP_Wait(150);
        }
        File.WriteAllLines(Path.Combine(dir, "drag-result.txt"), lines);
        File.WriteAllLines(Path.Combine(dir, "lens-fails.txt"), lensFailSamples);
    }

    static void RunExpandCapture(Shade test, GlassBackdrop bg, string dir)
    {
        var screen = Screen.PrimaryScreen.WorkingArea;
        int bodyX = screen.Left + (screen.Width - (int)Math.Ceiling(845 * test.scale)) / 2;
        int bodyY = screen.Top + 32;
        foreach (string mode in new[] { "white", "dark", "bars" })
        {
            bg.mode = mode;
            bg.lineX = bg.lineY = -1;
            bg.splitX = 0;
            bg.Invalidate();
            GP_Wait(200);
            GP_ShowBody(test, bodyX, bodyY);
            GP_Record(test, bg, dir, "expand-" + mode, () => test.box.Text = "steam", 460);
            GP_Wait(200);
            GP_Record(test, bg, dir, "collapse-" + mode, () => test.box.Text = "", 460);
            GP_Wait(200);
            test.HidePanel();
            GP_Wait(200);
        }
    }

    bool gpBurst;
    partial void ConstrainProbePosition(ref Point body)
    {
        if (!gpBurst)
            return;
        var area = GP_Strip();
        body.X = area.Left + (area.Width - (int)Math.Ceiling(surface.Width * scale)) / 2;
        body.Y = area.Top + (int)Math.Ceiling(ShadowPadTop * dpi) + 1;
    }

    static void GP_CaretFrames(Shade t, string dir, string name, Action trigger)
    {
        var origin = t.box.PointToScreen(new W.Point(0, t.box.ActualHeight / 2));
        var crop = new Rectangle((int)origin.X - 8, (int)origin.Y - 26, 90, 52);
        if (!GP_Strip().Contains(crop))
            throw new InvalidOperationException("Caret outside top strip");
        var clock = new Stopwatch();
        var frames = new List<GP_Frame>();
        var timeline = new List<string> { "ms,length,index,animating" };
        EventHandler record = (s, e) => timeline.Add(clock.ElapsedMilliseconds + "," +
            t.box.Text.Length + "," + t.box.CaretIndex + "," + t.shapeAnimating);
        using (var gate = new ManualResetEventSlim(false))
        {
            Thread capture;
            GP_StartCapture(clock, gate, crop, 460, frames, t.hwnd, out capture);
            M.CompositionTarget.Rendering += record;
            clock.Start();
            gate.Set();
            GP_Wait(30);
            trigger();
            record(null, null);
            GP_Wait(500);
            M.CompositionTarget.Rendering -= record;
            capture.Join(2000);
            GP_SaveFrames(dir, name, frames, timeline, crop);
        }
    }

    [DllImport("user32")]
    static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32")]
    static extern bool SetKeyboardState(byte[] keys);

    // Simulate only the probe thread's keyboard state. The real global
    // shortcut is owned by the resident app. Never send input to its HWND.
    static void RunAltReleaseProbe(Shade t, string dir)
    {
        var report = new List<string>();
        var trace = new List<string> { "ms,phase,message,active,focus,wanted,pending,handled" };
        var clock = Stopwatch.StartNew();
        var source = W.Interop.HwndSource.FromHwnd(t.hwnd);
        var saved = new byte[256];
        if (!GetKeyboardState(saved)) throw new InvalidOperationException("Missing keyboard state");
        string phase = "init";
        int menus = 0, unhandled = 0;
        W.Interop.HwndSourceHook observe = delegate(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            var result = t.PanelMessage(h, msg, w, l, ref handled);
            if (msg == 6 || msg == 7 || msg == 8 || msg == 0x112 || (msg >= 0x100 && msg <= 0x106))
                trace.Add(clock.ElapsedMilliseconds + "," + phase + "," + msg.ToString("X") +
                          "," + t.panel.IsActive + "," + t.box.IsKeyboardFocused + "," +
                          t.panelWanted + "," + t.hidePending + "," + handled);
            if (msg == 0x112 && (w.ToInt64() & 0xfff0) == 0xf100)
            {
                trace.Add(clock.ElapsedMilliseconds + "," + phase + ",menu-arg-" + l.ToInt64() + ",,,,," + handled);
                menus++;
                if (!handled) unhandled++;
                // Do not allow a real system menu outside the test strip.
                handled = true;
            }
            return result;
        };
        source.RemoveHook(t.PanelMessage);
        source.AddHook(observe);
        Action<bool> alt = down =>
        {
            var keys = new byte[256];
            if (down) keys[18] = keys[164] = 0x80;
            if (!SetKeyboardState(keys)) throw new InvalidOperationException("Missing Alt state");
            if (t.panel.IsVisible)
                SendMessage(t.hwnd, down ? 0x104 : 0x105, (IntPtr)18,
                            (IntPtr)(down ? 0x20380001L : 0xC0380001L));
        };
        Action hotkey = () => SendMessage(t.Handle, 0x312, (IntPtr)1, (IntPtr)0x200001);
        Action letter = () =>
        {
            SendMessage(t.hwnd, 0x100, (IntPtr)83, (IntPtr)0x1F0001);
            SendMessage(t.hwnd, 0x102, (IntPtr)'s', (IntPtr)1);
            SendMessage(t.hwnd, 0x101, (IntPtr)83, (IntPtr)0xC01F0001);
        };
        int failures = 0;
        t.all = new List<Entry> { new Entry("Sample", "sample") };
        try
        {
            foreach (bool release in new[] { true, false })
            foreach (bool queued in new[] { false, true })
            foreach (int interval in queued ? new[] { 0, 30, 120, 350, 500 } :
                                             new[] { 0, 10, 25, 39, 45, 80, 160, 500 })
            {
                int gap = queued ? 10 : interval;
                int afterDelete = queued ? interval : 15;
                string id = (release ? "release-" : "hold-") +
                            (queued ? "queue-after-delete-" : "") + interval;
                t.HidePanelAndWait();
                phase = id + "-start";
                alt(true);
                hotkey();
                alt(false);
                GP_Wait(45);
                letter();
                GP_Wait(55);
                bool initial = t.box.Text == "s";
                phase = id + "-erase";
                SendMessage(t.hwnd, 0x100, (IntPtr)8, (IntPtr)0xE0001);
                SendMessage(t.hwnd, 0x101, (IntPtr)8, (IntPtr)0xC00E0001);
                if (afterDelete != 0) GP_Wait(afterDelete);
                bool empty = t.box.Text.Length == 0;
                int previous = menus, old = unhandled;
                phase = id + "-close";
                alt(true);
                hotkey();
                if (release) alt(false);
                if (gap > 0) GP_Wait(gap);
                bool overlap = t.hidePending;
                phase = id + "-open";
                if (release) alt(true);
                hotkey();
                alt(false);
                phase = id + "-type";
                if (queued)
                {
                    // TranslateMessage produces WM_CHAR. Do not inject a
                    // separate character that could mask a missing keydown.
                    PostMessage(t.hwnd, 0x100, (IntPtr)83, (IntPtr)0x1F0001);
                    PostMessage(t.hwnd, 0x101, (IntPtr)83, (IntPtr)0xC01F0001);
                }
                else
                    letter();
                GP_Wait(65);
                bool ok = initial && empty && t.panelWanted && t.box.Text == "s" &&
                          t.box.CaretIndex == 1 && t.box.IsKeyboardFocused &&
                          t.panel.Top * t.dpi + t.panel.ActualHeight * t.dpi <= GP_Strip().Bottom;
                report.Add(id + " input=" + ok + " pending=" + overlap + " menus=" +
                           (menus - previous) + " passedToDefault=" + (unhandled - old));
                if (!ok || unhandled != old) failures++;
            }
            // Directly query the hook without invoking the OS menu or closing the panel.
            bool blocked = false;
            t.PanelMessage(t.hwnd, 0x112, (IntPtr)0xf100, IntPtr.Zero, ref blocked);
            bool ordinary = !blocked;
            t.toggleAltPending = true;
            t.PanelMessage(t.hwnd, 0x112, (IntPtr)0xf100, (IntPtr)'x', ref blocked);
            bool named = !blocked;
            t.PanelMessage(t.hwnd, 0x112, (IntPtr)0xf060, IntPtr.Zero, ref blocked);
            bool close = !blocked;
            t.PanelMessage(t.hwnd, 0x100, (IntPtr)0x79, (IntPtr)1, ref blocked);
            t.PanelMessage(t.hwnd, 0x112, (IntPtr)0xf100, IntPtr.Zero, ref blocked);
            bool pass = ordinary && named && close && !blocked;
            report.Add("other-commands " + pass);
            if (!pass || menus == 0) failures++;
        }
        finally
        {
            SetKeyboardState(saved);
            t.HidePanelAndWait();
            source.RemoveHook(observe);
            source.AddHook(t.PanelMessage);
            File.WriteAllLines(Path.Combine(dir, "alt.txt"), report);
            File.WriteAllLines(Path.Combine(dir, "alt-trace.csv"), trace);
        }
        if (failures != 0) throw new InvalidOperationException("Alt failures: " + failures);
    }

    static void RunBurstProbe(Shade t, GlassBackdrop bg, string dir)
    {
        t.all = new List<Entry> { new Entry("Mock", "mock") };
        Action toggle = () => SendMessage(t.Handle, 0x312, (IntPtr)1, (IntPtr)0x200001);
        Action<bool> type = alt =>
        {
            SendMessage(t.hwnd, alt ? 0x104 : 0x100, (IntPtr)0x4D, (IntPtr)(alt ? 0x20320001 : 0x320001));
            SendMessage(t.hwnd, alt ? 0x106 : 0x102, (IntPtr)'m', (IntPtr)(alt ? 0x20320001 : 0x320001));
            SendMessage(t.hwnd, alt ? 0x105 : 0x101, (IntPtr)0x4D, (IntPtr)0xC0320001);
        };
        Action erase = () =>
        {
            SendMessage(t.hwnd, 0x100, (IntPtr)8, (IntPtr)0xE0001);
            SendMessage(t.hwnd, 0x101, (IntPtr)8, (IntPtr)0xC00E0001);
        };
        toggle();
        GP_Wait(370);
        if (!t.panelWanted)
            throw new InvalidOperationException("Probe suppressed");
        var lines = new List<string>();
        foreach (string color in new[] { "white", "dark" })
        {
            if (color == "dark") t.all.Clear();
            bg.mode = color;
            bg.Invalidate();
            GP_Wait(310);
            GP_CaretFrames(t, dir, color + "-first", () => type(false));
            lines.Add(color + "-first " + (t.box.Text == "m" && t.box.CaretIndex == 1));
            GP_CaretFrames(t, dir, color + "-last", erase);
            lines.Add(color + "-last " + (t.box.Text == "" && t.box.CaretIndex == 0));
            t.box.Clear();
        }
        type(false);
        GP_Wait(70);
        GP_CaretFrames(t, dir, "dark-reverse", erase);
        lines.Add("reverse " + (t.box.Text == "" && !t.shapeAnimating && t.pendingShape == null));
        GP_CaretFrames(t, dir, "dark-reopen", () =>
        {
            toggle();
            toggle();
            type(true);
        });
        lines.Add("reopen " + (t.box.Text == "m" && t.box.CaretIndex == 1 && !t.shapeAnimating));
        int count = 0, ok = 0, overlap = 0;
        foreach (int gap in new[] { 0, 8, 25, 39, 45, 90 })
        for (int i = 0; i < 6; i++)
        {
            toggle();
            if (gap > 0) GP_Wait(gap);
            if (t.hidePending) overlap++;
            toggle();
            if (i % 3 == 1) GP_Wait(5);
            if (i % 3 == 2) GP_Wait(25);
            type(i % 2 == 0);
            GP_Wait(35);
            count++;
            if (t.panelWanted && t.box.IsKeyboardFocused && t.box.Text == "m" &&
                t.box.CaretIndex == 1 && t.box.SelectionLength == 0 &&
                t.panel.Top * t.dpi + t.panel.ActualHeight * t.dpi <= GP_Strip().Bottom)
                ok++;
            else
                lines.Add("miss gap=" + gap + " trial=" + i + " length=" + t.box.Text.Length +
                          " caret=" + t.box.CaretIndex + " active=" + t.panel.IsActive);
        }
        // Only this probe thread's queue gets a synthetic Alt state.
        int held = 0, pumped = 0;
        for (int n = 0; n < 8; n++)
        {
            toggle();
            if (n % 2 != 0) GP_Wait(15);
            var saved = new byte[256];
            if (!GetKeyboardState(saved)) throw new InvalidOperationException("Missing key state");
            var keys = new byte[256];
            keys[18] = keys[164] = 0x80;
            try
            {
                if (!SetKeyboardState(keys)) throw new InvalidOperationException("No probe key state");
                toggle();
                if (n < 4)
                {
                    type(true);
                    if (t.box.Text == "m" && t.box.CaretIndex == 1) held++;
                }
                else
                {
                    PostMessage(t.hwnd, 0x104, (IntPtr)0x4D, (IntPtr)0x20320001);
                    PostMessage(t.hwnd, 0x105, (IntPtr)0x4D, (IntPtr)0xE0320001);
                    GP_Wait(65);
                    if (t.box.Text == "m" && t.box.CaretIndex == 1) pumped++;
                }
            }
            finally { SetKeyboardState(saved); }
            GP_Wait(40);
        }
        lines.Add("held-alt=" + held + "/4 queued-alt=" + pumped + "/4");
        toggle();
        toggle();
        System.Windows.Input.Keyboard.ClearFocus();
        SendMessage(t.hwnd, 0x106, (IntPtr)'m', (IntPtr)0x20320001);
        GP_Wait(40);
        lines.Add("transient-focus " + (t.box.Text == "m" && t.box.CaretIndex == 1));
        toggle();
        toggle();
        System.Windows.Input.Keyboard.ClearFocus();
        SendMessage(t.hwnd, 0x102, (IntPtr)'m', (IntPtr)0x00320001);
        GP_Wait(40);
        lines.Add("transient-plain " + (t.box.Text == "m" && t.box.CaretIndex == 1));
        lines.Add("typed=" + ok + "/" + count + " overlap=" + overlap);
        t.HidePanelAndWait();
        File.WriteAllLines(Path.Combine(dir, "burst.txt"), lines);
        if (held != 4 || pumped != 4 || ok != count || overlap == 0 || lines.Any(x => x.EndsWith("False")))
            throw new InvalidOperationException("Burst failed");
    }

    static void CheckMappedCapture(Shade t, GlassBackdrop bg, List<string> log)
    {
        var screen = Screen.PrimaryScreen.Bounds;
        t.panelDragging = true;
        int cases = 0, maxError = 0;
        foreach (double ratio in new[] { 1.2, 1.0 / 1.2, 1.0, .75, 1.5 })
        {
            var a = new BackdropReader.Rect {
                R = (int)Math.Round(screen.Width * ratio), B = (int)Math.Round(screen.Height * ratio)
            };
            var b = new BackdropReader.Rect { R = screen.Width, B = screen.Height };
            foreach (int move in new[] { 0, 24, -18, 0 })
            {
                GP_Wait(45);
                int x = (int)Math.Round((bg.lineX - 400) * ratio) + move;
                int y = (int)Math.Round((bg.lineY - 44) * ratio);
                int w = (int)Math.Round(760 * ratio), h = (int)Math.Round(120 * ratio);
                var area = new BackdropReader.Rect { L = x, R = x+w, T = y, B = y+h };
                BackdropReader.MapBounds(ref area, a, b);
                if (area.T < 0 || area.B + 48 > GP_Strip().Bottom ||
                    !t.reader.ReadMapped(area.L, area.T, area.R-area.L, area.B-area.T, w, h, move != 0))
                    throw new Exception("mapped capture");
                int xx = 0, yy = 0, stride = t.reader.Stride;
                var pixels = t.reader.Pixels;
                while (xx < w && pixels[20*stride + xx*4+2] < 128) xx++;
                while (yy < h && pixels[yy*stride + 80*4+1] < 128) yy++;
                int dx = x + xx - (int)Math.Round(bg.lineX * ratio);
                int dy = y + yy - (int)Math.Round(bg.lineY * ratio);
                log.Add("ratio=" + ratio + " move=" + move + " err=" + dx + "," + dy + " origin=" + area.L + "," + area.T);
                maxError = Math.Max(maxError, Math.Max(Math.Abs(dx), Math.Abs(dy)));
                cases++;
            }
        }
        t.panelDragging = false;
        log.Add("mapped=" + cases + " maxError=" + maxError);
        if (maxError > 2) throw new Exception("mapped deviation " + maxError);
    }

    static int GP_Chroma(byte[] pixels, int stride)
    {
        if (pixels == null || pixels.Length < stride * 55) return -1;
        int lo = 255, hi = -255;
        for (int x = stride / 4; x < stride * 4 / 5; x += 16)
        {
            int k = 52 * stride + x;
            int d = pixels[k + 2] - pixels[k];
            lo = Math.Min(lo, d);
            hi = Math.Max(hi, d);
        }
        return hi - lo;
    }
    static void RunReopenProbe(Shade t, GlassBackdrop bg, string dir)
    {
        var area = GP_Strip();
        int y = (int)Math.Ceiling(ShadowPadTop * t.dpi) + 1;
        var crop = new Rectangle(area.Width/2 - 220, y, 535, 96);
        if (!area.Contains(crop)) throw new Exception("strip");
        t.sizeMode = 1;
        var log = new List<string>();
        int run = 0;
        foreach (int delay in new[] { 3000, 280, 120, 800, 100, 3000, 3000, 350, 25, 35 })
        {
            t.lenses = run % 3 != 2;
            t.motion = run % 4 == 3 ? Motion.Off : Motion.On;
            bg.splitX = run % 2 == 0 ? 48 : 207;
            bool move = run % 4 < 2;
            bg.mode = move ? "leftStripe" : "diagonal";
            bg.Refresh();
            GP_Wait(100);
            GP_ShowBody(t, move ? 48 : area.Width/2 - 456, y);
            if (!t.blurEnabled || GP_Chroma(t.reader.Pixels, t.reader.Stride) < 70)
                throw new Exception("missing stripe source " + run + " wanted=" + t.panelWanted + " blur=" + t.blurEnabled + " chroma=" + GP_Chroma(t.reader.Pixels,t.reader.Stride));
            t.HidePanel();
            if (t.reader.Pixels != null || t.mistBrush.ImageSource != null || t.rimBlur != null ||
                t.corners.Any(image => image != null && image.Source != null))
                throw new Exception("previous image still attached");
            if (!move)
            {
                bg.mode = "plain";
                bg.Refresh();
            }
            GP_Wait(delay);
            var clock = new Stopwatch();
            var frames = new List<GP_Frame>();
            var raw = new List<string>();
            EventHandler record = (sender, e) => raw.Add(clock.ElapsedMilliseconds + ":" +
                GP_Chroma(t.reader.Pixels, t.reader.Stride));
            using (var gate = new ManualResetEventSlim(false))
            {
                Thread capture;
                GP_StartCapture(clock, gate, crop, 330, frames, t.hwnd, out capture);
                M.CompositionTarget.Rendering += record;
                clock.Start();
                gate.Set();
                t.Toggle();
                double focus = clock.Elapsed.TotalMilliseconds;
                bool gated = t.panel.Opacity == 0 && t.box.IsKeyboardFocused;
                if (run >= 8) SendMessage(t.hwnd, 0x102, (IntPtr)'s', IntPtr.Zero);
                GP_Wait(365);
                M.CompositionTarget.Rendering -= record;
                capture.Join();
                int worst = 0, bad = 0;
                double first = -1;
                foreach (var f in frames)
                {
                    int lo = 255, hi = -255;
                    for (int row = 8; row < 90; row += 8)
                        for (int x = 8; x < crop.Width; x += 8)
                        {
                            var c = f.bitmap.GetPixel(x, row);
                            lo = Math.Min(lo, c.R - c.B);
                            hi = Math.Max(hi, c.R - c.B);
                            if (first < 0 && Math.Abs(c.G - bg.splitX) > 8) first = f.ms;
                        }
                    if (hi-lo > 36) bad++;
                    if (hi-lo > worst && hi-lo > 36)
                        f.bitmap.Save(Path.Combine(dir, "stale-" + run + ".png"), ImageFormat.Png);
                    worst = Math.Max(worst, hi-lo);
                    f.bitmap.Dispose();
                }
                log.Add("run=" + run + " delay=" + delay + " focusMs=" + focus.ToString("F1") +
                    " firstMs=" + first.ToString("F1") + " frames=" + frames.Count +
                    " gated=" + gated + " bad=" + bad + " peak=" + worst + " raw=" + string.Join(",",raw));
                File.WriteAllLines(Path.Combine(dir, "reopen.txt"), log);
                if (run >= 8 && (t.box.Text != "s" || t.box.CaretIndex != 1))
                    throw new Exception("lost initial character");
                if (!t.blurEnabled || first < 0 || !t.box.IsKeyboardFocused || t.panel.Opacity != 1 ||
                    !gated || bad != 0 || frames.Count < 5)
                    throw new Exception("reopen " + run);
            }
            t.HidePanelAndWait();
            run++;
        }
        // Cancel before the dispatcher presents the new surface.
        t.Toggle();
        t.Toggle();
        GP_Wait(120);
        if (t.panelWanted || t.panel.IsVisible || t.blurEnabled)
            throw new Exception("cancelled open returned");
        // No capture device: the neutral fallback must still accept typing.
        t.reader.Dispose();
        t.Toggle();
        SendMessage(t.hwnd, 0x102, (IntPtr)'z', IntPtr.Zero);
        GP_Wait(210);
        if (t.blurEnabled || t.panel.Opacity != 1 || t.glass.Background != t.opaqueTint ||
            t.box.Text != "z" || !t.box.IsKeyboardFocused)
            throw new Exception("fallback");
        t.HidePanelAndWait();
        File.AppendAllText(Path.Combine(dir, "reopen.txt"), "cancel=True fallback=True first-key=True\n");
    }

    static void RunOpticsProbe(Shade t, GlassBackdrop bg, string dir)
    {
        var area = GP_Strip();
        if (area.Width < 1400 || area.Height < 200) throw new Exception("strip too small");
        int left = area.Width / 2 - 456, top = (int)Math.Ceiling(ShadowPadTop * t.dpi) + 2;
        t.sizeMode = 1;
        bg.mode = "print";
        bg.splitX = left + 495;
        GP_ShowBody(t, left, top);
        var log = new List<string>();
        foreach (string pattern in new[] { "print", "fabric", "swatches", "mixed", "diagonal" })
        {
            bg.mode = pattern;
            bg.Refresh();
            GP_Wait(260);
            t.RefreshBackdrop();
            GP_Wait(90);
            if (!t.blurEnabled || t.panel.Top*t.dpi + t.panel.ActualHeight*t.dpi > area.Bottom)
                throw new Exception(pattern + " wanted=" + t.panelWanted + " blur=" + t.blurEnabled +
                        " bottom=" + (t.panel.Top + t.panel.ActualHeight)*t.dpi + " strip=" + area.Bottom);
            GP_Capture(t, Path.Combine(dir, pattern + ".png"));
        }
        log.Add("strip=" + area + " grid=" + t.mist.PixelWidth + "x" + t.mist.PixelHeight);
        t.panelDragging = true;
        foreach (bool lens in new[] { true, false })
        {
            t.lenses = lens;
            if (!lens) t.StopLenses();
            var times = new List<double>();
            var clock = new Stopwatch();
            for (int i = 0; i < 108; i++)
            {
                int dx = (int)Math.Round(65 * Math.Sin(i * .21));
                t.panel.Left = (left + dx - ShadowPadLeft * t.dpi) / t.dpi;
                clock.Restart();
                t.RefreshBackdrop();
                clock.Stop();
                if (!t.blurEnabled) throw new Exception("drag capture");
                if (i >= 8) times.Add(clock.Elapsed.TotalMilliseconds);
                GP_Wait(15);
            }
            times.Sort();
            log.Add("lens=" + lens + " medianMs=" + times[49] + " p95Ms=" + times[94]);
        }
        t.panelDragging = false;
        t.HidePanel();
        GP_Wait(120);
        File.WriteAllLines(Path.Combine(dir, "optics.txt"), log);
    }

    static void RunMaterialProbe(Shade t, GlassBackdrop bg, string dir)
    {
        var area = GP_Strip();
        int bodyX = area.Width / 2 - 456, bodyY = (int)Math.Ceiling(ShadowPadTop * t.dpi) + 2;
        var log = new List<string>();
        t.sizeMode = 1;
        t.all = new[] { "Alpha", "Beta", "Gamma", "Delta", "Echo", "Foxtrot" }
            .Select(n => new Entry("Sample " + n, "test-" + n)).ToList();
        bg.mode = "material";
        bg.splitX = bodyX + 320;
        GP_ShowBody(t, bodyX, bodyY);
        foreach (string name in new[] { "dark30", "dark70", "reverse", "cross", "cards", "long", "mixedline", "scroll", "color", "dark", "light" })
        {
            bg.lineX = name == "reverse" ? 1 : 0;
            bg.splitX = bodyX + (name == "dark30" ? 320 : name == "dark70" ? 610 :
                        name == "cross" ? 131 : name == "dark" ? 1100 : name == "light" ? -1 : 445);
            bg.mode = name == "color" ? "wallpaper" : "material";
            bg.Refresh();
            t.box.Text = name == "cards" ? "sam" : name == "long" ? new string('w', 32) :
                         name == "mixedline" ? "Shade 中文 search 测试 Shade 中文 search 测试" :
                         name == "scroll" ? new string('w', 64) : "";
            if (name == "scroll") t.box.CaretIndex = t.box.Text.Length;
            GP_Wait(490);
            t.RefreshBackdrop();
            GP_Wait(100);
            if (!t.blurEnabled || t.panel.Top*t.dpi + t.panel.ActualHeight*t.dpi > area.Bottom)
                throw new Exception("material strip");
            var ink = t.box.Foreground as M.SolidColorBrush;
            var esc = (M.SolidColorBrush)((System.Windows.Controls.TextBlock)t.panel.FindName("EscapeText")).Foreground;
            log.Add(name + " query=" + (ink == null ? "mixed" : ink.Color.ToString()) + " esc=" + esc.Color + " offset=" + t.box.HorizontalOffset + " x=" + bodyX + " y=" + bodyY);
            GP_Capture(t, Path.Combine(dir, name + ".png"));
        }
        t.HidePanel();
        GP_Wait(120);
        File.WriteAllLines(Path.Combine(dir, "material.txt"), log);
    }

    static void RunCalibration(Shade t, GlassBackdrop bg, string dir)
    {
        var area = GP_Strip();
        var log = new List<string>();
        log.Add("strip=" + area + " dpi=" + t.dpi);
        if (area.Width < 1350 || area.Height < 200)
            throw new InvalidOperationException("Calibration requires a wider top strip");
        t.sizeMode = 1;
        int bodyY = (int)Math.Ceiling(ShadowPadTop * t.dpi) + 2;
        int index = 0;
        t.all = new List<Entry> { new Entry("Sample A", "sample-a") };
        foreach (int offset in new[] { 80, area.Width / 3, area.Width - 1040 })
        {
            int x = area.Left + offset;
            bg.mode = "calibrate";
            bg.lineX = offset + 540;
            bg.lineY = bodyY + 44;
            bg.Refresh();
            t.box.Clear();
            GP_ShowBody(t, x, bodyY);
            if (offset == area.Width / 3) CheckMappedCapture(t, bg, log);
            foreach (string state in new[] { "still", "drag", "reverse", "release", "expanded", "drag", "reverse", "release" })
            {
                t.panelDragging = state == "drag" || state == "reverse";
                int dx = state == "drag" ? 62 : state == "reverse" ? 24 : 0;
                t.panel.Left = (x + dx - ShadowPadLeft * t.dpi) / t.dpi;
                if (state == "expanded") t.box.Text = "sam";
                GP_Wait(state == "expanded" ? 400 : 70);
                t.RefreshBackdrop();
                GP_Wait(65);
                var origin = t.BodyOriginPx();
                int m = t.backdropMargin, stride = t.reader.Stride;
                var pixels = t.reader.Pixels;
                if (pixels == null || !t.blurEnabled || t.panel.Top*t.dpi + t.panel.ActualHeight*t.dpi > area.Bottom)
                    throw new Exception(state + " pixels=" + (pixels != null) + " blur=" + t.blurEnabled +
                        " wanted=" + t.panelWanted + " bottom=" + (t.panel.Top + t.panel.ActualHeight)*t.dpi + " strip=" + area.Bottom);
                int xx = 0, yy = 0;
                while (xx < t.backdropW && pixels[(m+12)*stride + (xx+m)*4+2] < 128) xx++;
                while (yy < t.backdropH && pixels[(m+yy)*stride + (m+60)*4+1] < 128) yy++;
                int ex = origin.X + xx - area.Left - bg.lineX, ey = origin.Y + yy - area.Top - bg.lineY;
                log.Add(index + " " + state + " origin=" + origin + " dx=" + ex + " dy=" + ey);
                using (var bitmap = new Bitmap(area.Width, area.Height))
                {
                    using (var g = Graphics.FromImage(bitmap))
                        g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                    bitmap.Save(Path.Combine(dir, "grid-" + index++ + ".png"), ImageFormat.Png);
                }
            }
            t.HidePanel();
            GP_Wait(100);
        }
        File.WriteAllLines(Path.Combine(dir, "calibration.txt"), log);
        if (log.Any(line => line.Contains(" dx=") && !line.EndsWith(" dx=0 dy=0")))
            throw new Exception("calibration deviation");
    }

    static void RunResultsProbe(Shade t, GlassBackdrop bg, string dir)
    {
        var strip = GP_Strip();
        var log = new List<string>();
        int errors = 0;
        Action<string, bool> check = (name, ok) =>
        {
            log.Add(name + " " + ok);
            if (!ok) errors++;
        };
        Func<string, Entry> app = x => new Entry("Sample " + x, "sample-" + x);
        Func<string, List<Entry>> apps = names => names.Select(c => app(c.ToString())).ToList();
        Func<Key, QueryAction> key = k => t.QueryKey(k, Mods.None, false);
        t.panel.Top = (strip.Top + 1) / t.dpi;
        t.panel.Left = (strip.Left + strip.Width / 4) / t.dpi;
        t.all = apps("ABC");
        t.PrepareAppearance();
        t.ShowQuery();
        t.StartAppearance();
        t.box.Text = "sam";
        GP_Wait(400);
        check("default-first", t.hits[t.pos].path == "sample-A");
        t.ApplyIndex(apps("CAB"));
        check("default-stable", t.hits[t.pos].path == "sample-A" && !t.SpaceOpens());
        t.box.Text = "samp";
        check("new-query-reranks", t.hits[t.pos].path == "sample-C");
        t.MoveBy(2);
        check("choose-B", t.hits[t.pos].path == "sample-B");
        var oldCard = (System.Windows.Controls.Border)t.rows.Children[t.pos];
        var oldEntry = t.hits[t.pos];
        check("current-card", t.CurrentCard(oldCard, t.pos, oldEntry));
        t.ApplyIndex(apps("BAC"));
        check("detached-card", !t.CurrentCard(oldCard, 2, oldEntry));
        check("follow-reorder", t.hits[t.pos].path == "sample-B" && t.SpaceOpens());
        t.ApplyIndex(apps("ACDEFGHB"));
        check("beyond-six", t.hits.Count == 6 && t.hits[t.pos].path == "sample-B" && t.SpaceOpens());
        t.ApplyIndex(apps("AC"));
        check("removed-enter", key(Key.Enter) == QueryAction.Handled);
        check("removed-space", key(Key.Space) != QueryAction.Open);
        foreach (Mods mod in new[] { Mods.Alt, Mods.Shift, Mods.Control })
            check("removed-" + mod, t.QueryKey(Key.Enter, mod, false) == QueryAction.Handled);
        var notice = (System.Windows.Controls.TextBlock)t.panel.FindName("SelectionNotice");
        GP_Wait(350);
        check("notice", notice.IsVisible && notice.ActualWidth > 0);
        GP_Capture(t, Path.Combine(dir, "missing-light.png"));
        bg.mode = "dark";
        bg.Invalidate();
        GP_Wait(400);
        GP_Capture(t, Path.Combine(dir, "missing-dark.png"));
        t.box.Text += " ";
        check("space-does-not-unblock", key(Key.Enter) == QueryAction.Handled);
        t.ApplyIndex(apps("CA"));
        check("refresh-still-blocked", key(Key.Enter) == QueryAction.Handled);
        key(Key.Tab);
        check("notice-cleared", notice.Visibility == W.Visibility.Collapsed);
        check("tab-reselect", t.SpaceOpens() && t.pos == 0 && key(Key.Enter) == QueryAction.Open);
        t.box.Text = "sample";
        t.MoveBy(1);
        var changed = apps("CA");
        changed[1].target = "new-target";
        t.ApplyIndex(changed);
        check("shortcut-retarget", key(Key.Enter) == QueryAction.Handled);
        key(Key.Down);
        check("arrow-reselect", t.pos == 0 && t.SpaceOpens());
        t.ApplyIndex(apps(""));
        check("nothing-left", t.hits.Count == 0 && key(Key.Enter) == QueryAction.Handled);
        t.ApplyIndex(apps("ABC"));
        check("no-auto-substitute", key(Key.Enter) == QueryAction.Handled);
        t.box.Text = "sampleb";
        check("edit-unblocks", key(Key.Enter) == QueryAction.Open && t.hits[t.pos].path == "sample-B");
        t.box.Text = "sam";
        t.MoveBy(1);
        t.SaveQueryPosition();
        t.StopWheel();
        t.resume = true;
        t.ApplyIndex(apps("AC"));
        t.RestoreQueryPosition();
        check("missing-while-away", !t.SpaceOpens() && key(Key.Enter) == QueryAction.Handled);
        t.box.Text = "samplec";
        check("edit-after-resume", key(Key.Enter) == QueryAction.Open && t.hits[t.pos].path == "sample-C");
        t.refreshAgain = true;
        check("skip-superseded", !t.IndexIsCurrent());
        t.refreshAgain = false;
        t.QueueRefresh();
        check("skip-pending", !t.IndexIsCurrent());
        t.changes.Stop();
        check("accept-current", t.IndexIsCurrent());
        t.ApplyIndex(apps("ABC"));
        int passed = 0;
        for (int n = 0; n < 30; n++)
        {
            string x = "ABC"[n % 3].ToString();
            t.box.Text = "sample" + x;
            t.ApplyIndex(apps(n % 2 == 0 ? "CBA" : "ABC"));
            if (t.hits.Count == 1 && t.hits[t.pos].path == "sample-" + x &&
                key(Key.Enter) == QueryAction.Open) passed++;
        }
        check("immediate-enter-" + passed + "/30", passed == 30);
        GP_Wait(350);
        check("strip", t.panel.Top * t.dpi + t.panel.ActualHeight * t.dpi <= strip.Bottom);
        t.HidePanelAndWait();
        File.WriteAllLines(Path.Combine(dir, "results.txt"), log);
        if (errors > 0) throw new InvalidOperationException("Result failures: " + errors);
    }

    static void RunContinuityProbe(Shade t, string dir)
    {
        var strip = GP_Strip();
        var lines = new List<string>();
        int failures = 0;
        Action<string, bool> check = (name, ok) =>
        {
            lines.Add(name + " " + ok);
            if (!ok) failures++;
        };
        t.all = new List<Entry> { new Entry("Sample A", "A"), new Entry("Sample B", "B") };
        t.panel.Top = (strip.Top + 1) / t.dpi;
        t.panel.Left = (strip.Left + strip.Width / 4) / t.dpi;
        t.PrepareAppearance();
        t.ShowQuery();
        t.StartAppearance();
        GP_Wait(120);
        t.box.Text = "sam";
        t.box.Select(1, 2);
        t.MoveBy(1);
        string path = t.hits[t.pos].path;
        t.launches.Add(new LaunchStamp { time = Environment.TickCount, pid = 123 });
        t.LostPanel();
        check("pending", t.regain.Enabled && t.restoreSelection);
        IntPtr foreign = new IntPtr(12345);
        int attempts = 0;
        t.ResolveInterruption(foreign, true, () => foreign, () => attempts++);
        check("denied-manual-resume", t.resume && !t.panelWanted && attempts == 1);
        t.LostPanel();
        check("late-deactivation-keeps-selection", t.restoreSelection);
        GP_Wait(100);
        t.ApplyIndex(new List<Entry> { t.all[1], t.all[0] });
        t.box.Select(0, 0);
        t.ShowQuery();
        t.RestoreQueryPosition();
        check("resume-target-after-reorder", t.hits[t.pos].path == path && t.SpaceOpens());
        check("resume-text-selection", t.box.Text == "sam" && t.box.SelectionStart == 1 &&
              t.box.SelectionLength == 2 && !t.resume);
        t.box.CaretIndex = 2;
        t.LostPanel();
        var current = foreign;
        t.ResolveInterruption(foreign, true, () => current, () => { attempts++; current = t.hwnd; });
        check("automatic", attempts == 2 && t.recoveries == 2 && t.box.CaretIndex == 2 &&
              t.SpaceOpens() && !t.regain.Enabled && t.panelWanted);
        t.LostPanel();
        t.ResolveInterruption(foreign, true, () => foreign, () => attempts++);
        check("two-attempt-limit", attempts == 2 && t.resume && !t.panelWanted);
        t.ShowQuery();
        t.RestoreQueryPosition();
        t.recoveries = 0;
        t.LostPanel();
        t.ResolveInterruption(foreign, true, () => new IntPtr(12346), () => attempts++);
        check("changed-foreground", attempts == 2 && !t.resume && !t.panelWanted);
        t.ShowQuery();
        t.LostPanel();
        t.ResolveInterruption(foreign, false, () => foreign, () => attempts++);
        check("unrelated-app", attempts == 2 && !t.resume && !t.panelWanted);
        t.ShowQuery();
        t.LostPanel();
        t.manualLeave = true;
        t.ResolveInterruption(foreign, true, () => foreign, () => attempts++);
        check("manual-during-recovery", attempts == 2 && !t.resume && !t.panelWanted);
        t.ShowQuery();
        t.manualLeave = true;
        t.LostPanel();
        check("manual-exit", !t.regain.Enabled && !t.panelWanted);
        t.manualLeave = false;
        t.ShowQuery();
        GP_Wait(100);
        check("rapid-reopen", t.panel.IsVisible && t.panelWanted && t.panel.Opacity == 1 && !t.hidePending);
        check("window-refused", WindowList.ActivationResult(false, false) == WindowList.SwitchResult.Denied);
        check("window-already-active", WindowList.ActivationResult(false, true) == WindowList.SwitchResult.Activated);
        check("window-accepted", WindowList.ActivationResult(true, false) == WindowList.SwitchResult.Activated);
        check("no-target", t.windows.Switch(new Entry("Fixture", "fixture.exe")) == WindowList.SwitchResult.NotFound);
        check("expiry", Fresh(14999, 0) && !Fresh(15000, 0) && Fresh(int.MinValue, int.MaxValue));
        check("exclude-self", !t.MatchLaunch(t.hwnd));
        t.waitingForDrop = true;
        t.LostPanel();
        check("drop-mode", t.panelWanted && !t.regain.Enabled);
        t.waitingForDrop = false;
        int reopened = 0;
        for (int i = 0; i < 12; i++)
        {
            t.HidePanel();
            t.PrepareAppearance();
            t.ShowQuery();
            t.StartAppearance();
            GP_Wait(50);
            if (t.panel.IsVisible && t.panelWanted && !t.hidePending && t.panel.Opacity == 1 &&
                t.box.IsKeyboardFocused && t.panel.Top * t.dpi + t.panel.ActualHeight * t.dpi <= strip.Bottom)
                reopened++;
        }
        check("rapid-12", reopened == 12);
        t.panelDragging = true;
        t.dragClockActive = timeBeginPeriod(1) == 0;
        M.CompositionTarget.Rendering += t.RenderPanelDrag;
        t.LostPanel();
        check("drag-close", !t.panelDragging && !t.dragClockActive && !t.panel.IsMouseCaptured);
        t.HidePanelAndWait();
        // The fixture is a second process restricted to GP_Strip. Never click
        // or type into the desktop, and do not assume Windows grants foreground.
        string fixture = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HitFixture.exe");
        string ready = Path.Combine(dir, "focus-" + Guid.NewGuid().ToString("N") + ".txt");
        string args = "0 0 1 \"" + Path.Combine(dir, "unused.txt") + "\" \"" + ready + "\" focus";
        t.launches.Clear();
        t.recoveries = 0;
        t.PrepareAppearance();
        t.ShowQuery();
        t.StartAppearance();
        t.box.Text = "sa";
        t.box.CaretIndex = 1;
        t.MoveBy(1);
        bool owned = GetForegroundWindow() == t.hwnd;
        using (var child = Process.Start(new ProcessStartInfo(fixture, args) { UseShellExecute = false }))
        {
            t.Remember(new Entry("Fixture", fixture), child);
            var clock = Stopwatch.StartNew();
            while (!File.Exists(ready) && clock.ElapsedMilliseconds < 4000)
                GP_Wait(30);
            GP_Wait(150);
            var target = new IntPtr(long.Parse(File.ReadAllText(ready)));
            int owner;
            GetWindowThreadProcessId(target, out owner);
            if (owner != child.Id)
                throw new InvalidOperationException("Fixture window mismatch.");
            check("recognize-child", t.MatchLaunch(target));
            check("child-query-caret", child.Id > 0 && t.box.Text == "sa" && t.box.CaretIndex == 1);
            lines.Add("foreground-before=" + owned + " automatic-attempts=" + t.recoveries +
                      " resumed=" + t.resume + " foreground-after=" + (GetForegroundWindow() == t.hwnd));
            if (t.recoveries > 0)
                check("handoff", (t.panelWanted && t.SpaceOpens() && t.box.IsKeyboardFocused) ||
                      (t.resume && t.restoreSelection));
            t.launches.Clear();
            check("ignore-unrelated-child", !t.MatchLaunch(target));
            PostMessage(target, 0x10, IntPtr.Zero, IntPtr.Zero);
            check("child-exit", child.WaitForExit(2500));
        }
        t.HidePanelAndWait();

        File.WriteAllLines(Path.Combine(dir, "continuity.txt"), lines);
        if (failures > 0)
            throw new InvalidOperationException("Continuity failures: " + failures);
    }

    static void RunKeyboardProbe(Shade t, string dir)
    {
        var strip = GP_Strip();
        var lines = new List<string>();
        int failures = 0;
        Action<string, bool> check = (name, ok) =>
        {
            lines.Add(name + " " + ok);
            if (!ok) failures++;
        };
        var none = Mods.None;
        Func<Key, QueryAction> key = k => t.QueryKey(k, none, false);
        Action<int> press = vk =>
        {
            SendMessage(t.hwnd, 0x100, (IntPtr)vk, (IntPtr)1);
            SendMessage(t.hwnd, 0x101, (IntPtr)vk, (IntPtr)0xC0000001);
        };
        t.all = new List<Entry> { new Entry("Sample A", "A"), new Entry("Sample B", "B"),
                                  new Entry("Sample C", "C") };
        t.panel.Top = (strip.Top + 1) / t.dpi;
        t.panel.Left = (strip.Left + strip.Width / 4) / t.dpi;
        t.PrepareAppearance();
        t.ShowQuery();
        t.StartAppearance();
        GP_Wait(150);
        check("focus", t.box.IsKeyboardFocused && t.panel.IsActive);
        check("empty", key(Key.Space) == QueryAction.Handled && key(Key.Enter) == QueryAction.Handled);
        key(Key.Up);
        check("running", t.view == -1);
        key(Key.Down);
        check("recent", t.view == 1);
        t.box.Text = "sam";
        t.box.CaretIndex = 3;
        check("default", t.hits.Count == 3 && !t.SpaceOpens() && key(Key.Space) == QueryAction.Edit &&
              key(Key.Enter) == QueryAction.Open);
        press(0x25);
        check("native-left", t.box.CaretIndex == 2 && !t.SpaceOpens());
        press(0x27);
        check("native-right", t.box.CaretIndex == 3 && !t.SpaceOpens());
        press(0x28);
        check("down-skips-default", t.pos == 1 && t.SpaceOpens());
        press(0x27);
        check("navigate-right", t.pos == 2 && t.box.CaretIndex == 3);
        press(0x25);
        check("navigate-left", t.pos == 1 && t.box.CaretIndex == 3);
        check("space-submit", key(Key.Space) == QueryAction.Open);
        check("shift-left", t.QueryKey(Key.Left, Mods.Shift, false) == QueryAction.Edit && !t.SpaceOpens());
        press(9);
        check("tab-select", t.pos == 0 && t.SpaceOpens() && t.box.IsKeyboardFocused);
        press(9);
        check("tab-next", t.pos == 1 && t.SpaceOpens());
        t.QueryKey(Key.Tab, Mods.Shift, false);
        check("shift-tab", t.pos == 0 && t.SpaceOpens());
        foreach (Key k in new[] { Key.Home, Key.End, Key.Back, Key.Delete, Key.A, Key.Right, Key.Left })
        {
            t.MoveBy(1);
            var mods = k == Key.A || k == Key.Left || k == Key.Right ? Mods.Control : none;
            check("edit-" + k, t.QueryKey(k, mods, false) == QueryAction.Edit && !t.SpaceOpens());
        }
        t.MoveBy(1);
        check("caret-before-resume", t.box.CaretIndex == 3 && t.box.SelectionLength == 0);
        SendMessage(t.hwnd, 0x100, (IntPtr)0x50, (IntPtr)0x00190001);
        SendMessage(t.hwnd, 0x102, (IntPtr)'p', (IntPtr)1);
        SendMessage(t.hwnd, 0x101, (IntPtr)0x50, (IntPtr)0xC0190001);
        check("resume-typing", t.box.Text == "samp" && !t.SpaceOpens() && t.pos == 0);
        t.box.Text = "sam";
        t.MoveBy(1);
        t.ReturnToEditing();
        check("click-edit", key(Key.Space) == QueryAction.Edit);
        bool foreground = GetForegroundWindow() == t.hwnd;
        SendMessage(t.hwnd, WheelMessage, (IntPtr)1, (IntPtr)t.wheelSession);
        check(foreground ? "wheel-foreground" : "wheel-ignore-background",
              foreground ? t.pos == 1 && t.SpaceOpens() : t.pos == 0 && !t.SpaceOpens());
        if (!foreground)
        {
            var wheel = new System.Windows.Input.MouseWheelEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120);
            wheel.RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent;
            t.panel.RaiseEvent(wheel);
        }
        check("wheel-space", t.pos == 1 && key(Key.Space) == QueryAction.Open);
        t.TrackComposition(0x10D);
        foreach (Key k in new[] { Key.Space, Key.Enter, Key.Escape, Key.Tab, Key.Down, Key.Up,
                                  Key.Left, Key.Right, Key.Back, Key.D1, Key.ImeProcessed })
            check("composition-" + k, key(k) == QueryAction.Edit && t.pos == 1);
        t.Navigate(1);
        check("composition-wheel", t.pos == 1);
        t.TrackComposition(0x10E);
        check("resume-after-ime", key(Key.Enter) == QueryAction.Open);
        var composition = new System.Windows.Input.TextComposition(
            System.Windows.Input.InputManager.Current, t.box, "",
            System.Windows.Input.TextCompositionAutoComplete.Off);
        System.Windows.Input.TextCompositionManager.StartComposition(composition);
        check("wpf-composing", t.composing && key(Key.Enter) == QueryAction.Edit &&
              key(Key.Escape) == QueryAction.Edit && key(Key.Space) == QueryAction.Edit);
        System.Windows.Input.TextCompositionManager.CompleteComposition(composition);
        check("wpf-complete", !t.composing);
        check("ime-key", key(Key.ImeProcessed) == QueryAction.Edit);
        t.wakeModifiers = Mods.Alt | Mods.Shift;
        check("wake-alt-shift", t.QueryKey(Key.Enter, Mods.Alt | Mods.Shift, false) == QueryAction.Open);
        t.ReleaseWakeKey(Key.LeftShift);
        check("wake-alt", t.QueryKey(Key.Enter, Mods.Alt, false) == QueryAction.Open);
        t.ReleaseWakeKey(Key.LeftAlt);
        check("reveal", t.QueryKey(Key.Enter, Mods.Alt, false) == QueryAction.Reveal);
        check("admin", t.QueryKey(Key.Enter, Mods.Control, false) == QueryAction.Elevated);
        check("fresh", t.QueryKey(Key.Enter, Mods.Shift, false) == QueryAction.Fresh);
        t.wakeSpace = true;
        check("held-space", t.QueryKey(Key.Space, none, true) == QueryAction.Handled);
        t.ReleaseWakeKey(Key.Space);
        check("space-again", key(Key.Space) == QueryAction.Open);
        check("held-enter", t.QueryKey(Key.Enter, none, true) == QueryAction.Handled);
        bool blocked = false;
        t.PanelMessage(t.hwnd, 0x100, (IntPtr)13, (IntPtr)0x40000001, ref blocked);
        check("repeat-before-focus", blocked);
        t.QueryKey(Key.D, Mods.Control, false);
        check("wait-for-drop", t.waitingForDrop && t.box.Text.Length == 0);
        t.box.Text = "sam";
        check("type-after-drop", !t.waitingForDrop && key(Key.Enter) == QueryAction.Open);
        check("esc", key(Key.Escape) == QueryAction.Close);
        press(0x1B);
        GP_Wait(100);
        check("esc-hidden", !t.panelWanted && !t.panel.IsVisible);
        File.WriteAllLines(Path.Combine(dir, "keyboard.txt"), lines);
        if (failures != 0)
            throw new InvalidOperationException("Keyboard failures: " + failures);
        int passed = 0;
        for (int i = 0; i < 100; i++)
        {
            t.HidePanelAndWait();
            t.box.Clear();
            t.PrepareAppearance();
            t.ShowQuery();
            t.StartAppearance();
            SendMessage(t.hwnd, i % 2 == 0 ? 0x106 : 0x102, (IntPtr)'s', (IntPtr)1);
            bool first = t.box.Text == "s" && t.box.CaretIndex == 1;
            SendMessage(t.hwnd, 0x102, (IntPtr)'a', (IntPtr)1);
            GP_Wait(10);
            if (first && t.box.IsKeyboardFocused && t.box.Text == "sa" && t.box.CaretIndex == 2 &&
                t.box.SelectionLength == 0 && t.panel.Top * t.dpi + t.panel.ActualHeight * t.dpi <= strip.Bottom)
                passed++;
            else
                lines.Add("step=" + i + " first=" + first + " focus=" + t.box.IsKeyboardFocused +
                          " active=" + t.panel.IsActive + " visible=" + t.panelWanted +
                          " size=" + t.box.Text.Length + " caret=" + t.box.CaretIndex +
                          " selection=" + t.box.SelectionLength + " bottom=" + (t.panel.Top+t.panel.ActualHeight)*t.dpi);
        }
        t.HidePanelAndWait();
        check("fast-input-" + passed + "/100", passed == 100);
        File.WriteAllLines(Path.Combine(dir, "keyboard.txt"), lines);
        if (failures != 0)
            throw new InvalidOperationException("Keyboard failures: " + failures);
    }

    static void RunCaretProbe(Shade test, GlassBackdrop bg, string dir)
    {
        var screen = Screen.PrimaryScreen.WorkingArea;
        int bodyX = screen.Left + (screen.Width - (int)Math.Ceiling(845 * test.scale)) / 2;
        int bodyY = screen.Top + 32;
        bg.mode = "bars";
        bg.lineX = bg.lineY = -1;
        bg.splitX = 0;
        bg.Invalidate();
        GP_Wait(120);
        var lines = new List<string>();
        foreach (string path in new[] { "char", "syschar", "keychar", "keysys" })
        {
            for (int trial = 0; trial < 6; trial++)
            {
                test.HidePanel();
                GP_Wait(120);
                test.box.Clear();
                test.Place();
                test.panel.Left = (bodyX - 24 * test.dpi) / test.dpi;
                test.panel.Top = (bodyY - 24 * test.dpi) / test.dpi;
                test.PrepareAppearance();
                test.ShowQuery();
                test.StartAppearance();
                GP_Wait(40);
                bool focused = test.box.IsKeyboardFocused;
                if (path == "keychar")
                    SendMessage(test.hwnd, 0x100, (IntPtr)0x53, (IntPtr)0x00110001);
                else if (path == "keysys")
                    SendMessage(test.hwnd, 0x104, (IntPtr)0x53, (IntPtr)0x20110001);
                bool sysChar = path == "syschar" || path == "keysys";
                SendMessage(test.hwnd, sysChar ? 0x106 : 0x102, (IntPtr)'s', (IntPtr)1);
                if (path == "keychar")
                    SendMessage(test.hwnd, 0x101, (IntPtr)0x53, (IntPtr)0xC0110001);
                else if (path == "keysys")
                    SendMessage(test.hwnd, 0x105, (IntPtr)0x53, (IntPtr)0xE0110001);
                string immediate = "t0 text=[" + test.box.Text + "] caret=" + test.box.CaretIndex +
                                   " start=" + test.box.SelectionStart + " len=" + test.box.SelectionLength;
                GP_Wait(40);
                string after40 = "t40 text=[" + test.box.Text + "] caret=" + test.box.CaretIndex +
                                  " start=" + test.box.SelectionStart + " len=" + test.box.SelectionLength;
                GP_Wait(220);
                string after260 = "t260 text=[" + test.box.Text + "] caret=" + test.box.CaretIndex +
                                   " start=" + test.box.SelectionStart + " len=" + test.box.SelectionLength +
                                   " focus=" + test.box.IsKeyboardFocused + " active=" + test.panel.IsActive +
                                   " fg=" + (GetForegroundWindow() == test.hwnd);
                lines.Add(path + " trial=" + (trial + 1) + " focusedAtType=" + focused + " | " +
                          immediate + " | " + after40 + " | " + after260);
            }
        }
        test.HidePanel();
        GP_Wait(120);
        File.WriteAllLines(Path.Combine(dir, "caret.txt"), lines);
    }

    static void RunThemeProbe(Shade test, GlassBackdrop bg, string dir)
    {
        var screen = Screen.PrimaryScreen.WorkingArea;
        int bodyX = screen.Left + (screen.Width - (int)Math.Ceiling(845 * test.scale)) / 2;
        int bodyY = screen.Top + 32;
        int bodyW = (int)Math.Ceiling(845 * test.scale);
        bg.mode = "mixed";
        bg.splitX = bodyX + (int)Math.Round(bodyW * .60) - bg.Left;
        bg.lineX = bg.lineY = -1;
        bg.Invalidate();
        GP_Wait(150);
        test.HidePanel();
        GP_Wait(120);
        test.box.Clear();
        test.Place();
        test.panel.Left = (bodyX - 24 * test.dpi) / test.dpi;
        test.panel.Top = (bodyY - 24 * test.dpi) / test.dpi;
        test.PrepareAppearance();
        test.ShowQuery();
        test.StartAppearance();
        GP_Wait(600);
        var lines = new List<string>();
        // The hint and the Esc key are on opposite sides of the split.
        var escape = (System.Windows.Controls.TextBlock)test.panel.FindName("EscapeText");
        var hint = (System.Windows.Controls.TextBlock)test.panel.FindName("Hint");
        bool split = hint.Foreground == Ink(false, 196) && escape.Foreground == Ink(true, 221);
        lines.Add("split-ink=" + split);
        test.all = new List<Entry> { new Entry("Steam", "sample-steam") };
        lines.Add("mixed60dark40light=" + test.LightTheme);
        test.box.Text = "steam";
        GP_Wait(500);
        lines.Add("mixed-after-expand=" + test.LightTheme);
        var card = (ResultCard)test.rows.Children[0];
        test.box.Select(1, 3);
        bool first = !card.Light && card.Selected;
        bg.mode = "white";
        bg.Invalidate();
        GP_Wait(350);
        lines.Add("all-light=" + test.LightTheme);
        bool changed = card.Light && test.LightTheme;
        bg.mode = "dark";
        bg.Invalidate();
        test.panelDragging = true;
        for (int i = 0; i < 5; i++)
        {
            test.RefreshBackdrop();
            GP_Wait(80);
        }
        bool drag = !test.LightTheme && !card.Light && escape.Foreground == Ink(false, 221);
        lines.Add("drag-local-ink=" + drag);
        test.panelDragging = false;
        for (int i = 0; i < 3; i++)
        {
            test.RefreshBackdrop();
            GP_Wait(80);
        }
        lines.Add("after-drag=" + test.LightTheme);
        bool stable = first && changed && card == test.rows.Children[0] && card.Selected &&
                      test.box.SelectionStart == 1 && test.box.SelectionLength == 3;
        lines.Add("same-card-and-selection=" + stable);
        test.HidePanel();
        GP_Wait(150);
        File.WriteAllLines(Path.Combine(dir, "theme.txt"), lines);
        if (!split || !drag || !stable) throw new Exception("local ink regression");
    }
}

class Probe
{
    [STAThread]
    public static void Main(string[] args)
    {
        try { Shade.RunGlassProbe(args); }
        catch (Exception ex)
        {
            string dir = args.Length > 1 ? args[1] : Path.GetTempPath();
            File.WriteAllText(Path.Combine(dir, "probe-error.txt"), ex.ToString());
            Environment.ExitCode = 1;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

sealed partial class Editor : Form
{
    sealed class Sheet : Control
    {
        public Action<double, Point> Zoom;
        uint distance;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x119 && Zoom != null && Pinch.Process(m.LParam, ref distance, Zoom))
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }
        public Sheet()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }
    Bitmap pic;
    readonly Sheet sheet = new Sheet();
    readonly Panel viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = false };
    readonly Palette tools;
    readonly List<Bitmap> history = new List<Bitmap>();
    readonly List<Point> line = new List<Point>();

    readonly Swatches shades = new Swatches();
    readonly Timer animation = new Timer { Interval = 15 };
    double target;
    Point anchor;
    bool exporting;
    void ShowColors()
    {
        if (shades.Visible)
        {
            shades.Hide();
            return;
        }
        shades.ink = ink;
        AlignColors();
        Glass.Prepare(shades);
        shades.Show(tools);
    }
    void AlignColors()
    {
        var b = Screen.FromRectangle(tools.Bounds).WorkingArea;
        int y = tools.Bottom + 6;
        if (y + shades.Height > b.Bottom ||
            new Rectangle(tools.Left, y, shades.Width, shades.Height).IntersectsWith(Bounds))
            y = tools.Top - shades.Height - 6;
        shades.Location = new Point(
            Math.Max(b.Left, Math.Min(b.Right - shades.Width, tools.Left + (tools.Width - shades.Width) / 2)),
            Math.Max(b.Top, y));
    }

    readonly ToolTip tips = new ToolTip();
    Color ink = Color.FromArgb(255, 82, 76);
    double zoom = 1;
    Point start, last, down;
    bool drawing;
    string mode = "";
    bool continuous, testMove;
    float stroke
    {
        get {
            return Math.Max(1, (float)(new[] { 2, 4, 8 }[shades.weight] / zoom));
        }
    }
    static Color dark = Color.FromArgb(31, 32, 37);
    void Command(string name)
    {
        bool wasActive = name == mode;
        if (name != "颜色" && name != "关闭")
            FinishText(true);
        switch (name)
        {
        case "关闭":
            Close();
            return;

        case "保存":
            Save();
            break;
        case "撤销":
            Undo();
            break;
        case "颜色":
            ShowColors();
            break;
        default:
            shades.Hide();
            SelectMode(wasActive ? "" : name);
            break;
        }
        Title();
    }
    void AlignTools()
    {
        if (tools == null || tools.IsDisposed)
            return;
        tools.Location = Palette.ToolPosition(Bounds, Screen.FromRectangle(Bounds).WorkingArea, tools.Size);
        if (shades.Visible)
            AlignColors();
    }
    void RepeatTool(string name)
    {
        FinishText(true);
        shades.Hide();
        SelectMode(name, true);
    }
    void CompleteMark()
    {
        if (!continuous)
            SelectMode("");
    }
    void SelectMode(string name, bool repeat = false)
    {
        continuous = repeat;
        mode = name;
        drawing = false;
        sheet.Invalidate();
        sheet.Cursor = name == "" ? Cursors.SizeAll : name == "文字" ? Cursors.IBeam : Cursors.Cross;
        Title();
    }
    void Title()
    {
        tools.Continuous = continuous;
        tools.Selected = mode;
        tools.Ink = ink;
        tools.CanUndo = history.Count > 0;
        tools.Invalidate();
    }
    readonly bool privacy;
    public Editor(Bitmap image, Point? origin = null, bool privacy = false)
    {
        pic = image;
        this.privacy = privacy;
        Text = privacy ? "Shade 隐私截图" : "Shade 图片";
        Font = new Font("Microsoft YaHei UI", 9);
        ForeColor = Color.White;
        BackColor = Color.FromArgb(93, 102, 113);
        Padding = new Padding(1);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        tools = new Palette(Command, RepeatTool, privacy);
        glow.Tick += (s, e) =>
        {
            glow.Stop();
            BackColor = Color.FromArgb(93, 102, 113);
        };
        InitText();
        shades.Changed = () =>
        {
            ink = shades.ink;
            if (draft != null)
            {
                draft.Ink = ink;
                if (draft.Weight != shades.weight)
                {
                    draft.Size = TextSize();
                    draft.Weight = shades.weight;
                }
                StyleText();
                input.Focus();
            }
            Title();
        };

        viewport.BackColor = Color.FromArgb(19, 20, 23);
        viewport.Controls.Add(sheet);
        Controls.Add(viewport);
        StartPosition = FormStartPosition.Manual;
        var bounds = Screen.FromPoint(origin ?? Cursor.Position).WorkingArea;
        if (!origin.HasValue)
            zoom = Math.Min(1, Math.Min(bounds.Width * .65 / pic.Width, bounds.Height * .65 / pic.Height));
        ClientSize = new Size((int)Math.Round(pic.Width * zoom) + 2, (int)Math.Round(pic.Height * zoom) + 2);
        Location = origin.HasValue ? new Point(origin.Value.X - 1, origin.Value.Y - 1)
                                   : new Point(bounds.Left + (bounds.Width - Width) / 2,
                                               bounds.Top + (bounds.Height - Height) / 2);
        LocationChanged += (s, e) => AlignTools();
        Shown += (s, e) =>
        {
            AlignTools();
            if (Opacity > 0)
            {
                Glass.Prepare(tools);
                tools.Show(this);
            }
        };
        viewport.Resize += (s, e) => LayoutSheet();
        sheet.Paint += (s, e) =>
        {
            var g = e.Graphics;
            g.ScaleTransform((float)zoom, (float)zoom);
            g.DrawImage(pic, new Rectangle(0, 0, pic.Width, pic.Height));
            DrawNotes(g);
            if (drawing && !exporting && mode != "文字")
                PaintMark(g, true);
            g.ResetTransform();
            Outline(g);
        };
        sheet.MouseDown += BeginStroke;
        sheet.MouseMove += ContinueStroke;
        sheet.MouseUp += EndStroke;
        sheet.MouseCaptureChanged += (s, e) =>
        {
            if (!sheet.Capture)
            {
                grip = -1;
                drawing = false;
                sheet.Invalidate();
            }
        };
        sheet.Zoom = (factor, center) =>
        {
            if (drawing)
                return;
            animation.Stop();
            anchor = center;
            ScaleTo(zoom * factor);
        };
        MouseWheel += (s, e) =>
        {
            if (drawing)
                return;
            if (!animation.Enabled)
                target = zoom;
            anchor = Cursor.Position;
            target = Math.Max(Math.Min(.1, 500.0 / Math.Max(pic.Width, pic.Height)),
                              Math.Min(Math.Min(10, 30000.0 / Math.Max(pic.Width, pic.Height)),
                                       target * Math.Pow(1.105, e.Delta / 120.0)));
            animation.Start();
        };
        animation.Tick += (s, e) =>
        {
            double delta = target - zoom;
            if (Math.Abs(delta) < zoom * .002)
            {
                animation.Stop();
                ScaleTo(target);
                return;
            }
            ScaleTo(zoom + delta * .35);
        };
        KeyDown += (s, e) =>
        {
            if (TextKey(e))
                return;
            if (e.KeyCode == Keys.Escape)
            {
                shades.Hide();
                SelectMode("");
            }
            else if (e.Control && e.KeyCode == Keys.Z)
                Undo();
            else if (e.Control && e.KeyCode == Keys.C)
                Copy();
            else if (e.Control && e.KeyCode == Keys.S)
                Save();
            else
                return;
            e.SuppressKeyPress = true;
        };
        SelectMode("");
        LayoutSheet();
    }
    [System.Runtime.InteropServices.DllImport("user32")]
    static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32")]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    void LayoutSheet()
    {
        var w = Math.Max(1, (int)Math.Round(pic.Width * zoom));
        var h = Math.Max(1, (int)Math.Round(pic.Height * zoom));
        sheet.Bounds = new Rectangle(
            Math.Max(0, (viewport.ClientSize.Width - w) / 2) + viewport.AutoScrollPosition.X,
            Math.Max(0, (viewport.ClientSize.Height - h) / 2) + viewport.AutoScrollPosition.Y, w, h);
    }
    void ScaleTo(double z)
    {
        var pivot = Bounds.Contains(anchor) ? anchor : new Point(Left + Width / 2, Top + Height / 2);
        var wa = Screen.FromPoint(pivot).WorkingArea;
        double fx = (pivot.X - Left - 1 - viewport.AutoScrollPosition.X) / zoom,
               fy = (pivot.Y - Top - 1 - viewport.AutoScrollPosition.Y) / zoom;
        zoom = Math.Max(Math.Min(.1, 500.0 / Math.Max(pic.Width, pic.Height)),
                        Math.Min(z, Math.Min(10, 30000.0 / Math.Max(pic.Width, pic.Height))));
        int width = (int)Math.Round(pic.Width * zoom) + 2, height = (int)Math.Round(pic.Height * zoom) + 2;
        int w = Math.Min(wa.Width, width), h = Math.Min(wa.Height, height);
        int x = Math.Max(wa.Left, Math.Min(pivot.X - (int)Math.Round(fx * zoom) - 1, wa.Right - w));
        int y = Math.Max(wa.Top, Math.Min(pivot.Y - (int)Math.Round(fy * zoom) - 1, wa.Bottom - h));
        viewport.SuspendLayout();
        viewport.AutoScroll = width > w || height > h;
        Bounds = new Rectangle(x, y, w, h);
        LayoutSheet();
        viewport.ResumeLayout(true);
        if (viewport.AutoScroll)
            viewport.AutoScrollPosition = new Point(Math.Max(0, (int)(fx * zoom) - pivot.X + x + 1),
                                                    Math.Max(0, (int)(fy * zoom) - pivot.Y + y + 1));
        AlignTools();
        if (draft != null)
            StyleText();
        sheet.Invalidate();
    }
    Point Pixel(Point p)
    {
        return new Point(Math.Max(0, Math.Min(pic.Width - 1, (int)(p.X / zoom))),
                         Math.Max(0, Math.Min(pic.Height - 1, (int)(p.Y / zoom))));
    }
    void BeginStroke(object sender, MouseEventArgs e)
    {
        animation.Stop();
        shades.Hide();
        exporting = (ModifierKeys & Keys.Control) != 0;
        if (exporting || e.Button != MouseButtons.Left || mode != "文字" ||
            (draft != null && ((!continuous && GripAt(e.Location) < 0) || (ModifierKeys & Keys.Shift) != 0)))
            FinishText(true);
        if (e.Button == MouseButtons.Middle ||
            (e.Button == MouseButtons.Left && !exporting && (mode == "" || (ModifierKeys & Keys.Shift) != 0)))
        {
            if (testSink != null)
            {
                testMove = true;
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            return;
        }
        if (e.Button != MouseButtons.Left)
        {
            SelectMode("");
            return;
        }
        start = last = Pixel(e.Location);
        down = e.Location;
        line.Clear();
        line.Add(start);
        if (!exporting && mode == "文字")
        {
            TextDown(e);
            return;
        }
        sheet.Capture = true;
        drawing = true;
    }
    void ContinueStroke(object sender, MouseEventArgs e)
    {
        if (!drawing && mode == "文字")
        {
            TextMove(e);
            return;
        }
        if (!drawing)
            return;
        if (exporting)
        {
            if (Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) > 7)
            {
                drawing = false;
                sheet.Capture = false;
                ExportDrag();
            }
            return;
        }
        last = Pixel(e.Location);
        if (mode == "画笔")
            line.Add(last);
        sheet.Invalidate();
    }
    void EndStroke(object sender, MouseEventArgs e)
    {
        if (grip >= 0)
        {
            TextUp();
            return;
        }
        if (!drawing)
            return;
        drawing = false;
        last = Pixel(e.Location);
        sheet.Capture = false;
        if (!exporting && mode == "文字")
        {
            TextUp();
            return;
        }
        if (exporting || start == last && line.Count < 2)
            return;
        Remember();
        if (mode == "打码")
            PrepareMask();
        using (var g = Graphics.FromImage(pic)) PaintMark(g, false);
        AutoCopy();
        CompleteMark();
        sheet.Invalidate();
    }
    public static bool CheckPrivacy()
    {
        using (var ed = new Editor(new Bitmap(320, 180), null, true))
        {
            int copies = 0;
            Color copied = Color.Empty;
            ed.testSink = img =>
            {
                copies++;
                copied = img.GetPixel(44, 44);
            };
            ed.Opacity = 0;
            ed.Show();
            ed.OpenText(new Rectangle(8, 8, 200, 50), -1);
            ed.input.Text = "private";
            ed.FinishText(true);
            ed.Undo();
            using (var g = Graphics.FromImage(ed.pic)) g.Clear(Color.White);
            ed.pic.SetPixel(44, 44, Color.Black);
            ed.SelectMode("打码");
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 20, 20, 0));
            ed.EndStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0));
            if (copies != 0 || ed.pic.GetPixel(44, 44).ToArgb() == Color.Black.ToArgb())
                return false;
            ed.Copy();
            using (var image = ed.Composite()) using (var png = new MemoryStream())
            {
                string path = null;
                var data = ed.DragData(image, png, ref path);
                if (path != null || data.GetDataPresent(DataFormats.FileDrop) || !data.ContainsImage())
                    return false;
                using (var result = new Bitmap(png)) if (result.GetPixel(44, 44).ToArgb() !=
                                                         copied.ToArgb()) return false;
            }
            ed.Undo();
            return copies == 1 && ed.pic.GetPixel(44, 44).ToArgb() == Color.Black.ToArgb();
        }
    }
    public static string Test(string folder)
    {
        var pic = new Bitmap(620, 310);
        using (var g = Graphics.FromImage(pic))
        {
            g.Clear(Color.WhiteSmoke);
            for (int i = 0; i < 620; i += 6)
                g.FillRectangle(Brushes.Teal, i, 210, 3, 70);
            using (var font = new Font("Segoe UI", 22)) g.DrawString("Shade", font, Brushes.Black, 30, 20);
        }
        using (var ed = new Editor(pic, new Point(142, 166)))
        {
            int copies = 0;
            Color copied = Color.Empty;
            ed.testSink = image =>
            {
                copies++;
                copied = image.GetPixel(504, 240);
            };
            ed.Opacity = 0;
            ed.Show();
            ed.Update();
            bool original =
                ed.sheet.PointToScreen(Point.Empty) == new Point(142, 166) && ed.sheet.Size == pic.Size;
            ed.ScaleTo(1.5);
            bool scaled = ed.sheet.Width == 930;
            ed.ScaleTo(1);
            int x = 25;
            foreach (var tool in new[] { "方框", "圆圈", "箭头", "画笔", "打码" })
            {
                ed.SelectMode(tool);
                int y = tool == "打码" ? 215 : 85;
                ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                ed.ContinueStroke(null, new MouseEventArgs(MouseButtons.Left, 1, x + 47, y + 48, 0));
                ed.ContinueStroke(null, new MouseEventArgs(MouseButtons.Left, 1, x + 95, y + 12, 0));
                ed.EndStroke(null, new MouseEventArgs(MouseButtons.Left, 1, x + 95, y + 54, 0));
                x += 118;
            }
            bool once = ed.mode == "";
            int marks = ed.history.Count;
            var before = ed.pic.GetPixel(504, 240);
            bool synced = copies == 5 && before == copied;
            ed.Undo();
            bool undo = ed.history.Count == 4 && ed.pic.GetPixel(504, 240) != before;
            synced &= copies == 6 && copied == ed.pic.GetPixel(504, 240);
            ed.SelectMode("文字");
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 330, 18, 0));
            ed.EndStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 582, 65, 0));
            ed.input.Text = "待修改";
            ed.FinishText(true);
            bool autoExit = ed.mode == "";
            ed.SelectMode("文字");
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 354, 24, 0));
            bool textOk = ed.input.Text == "待修改" && ed.draft.Box.Width == 253;
            ed.input.Text = "图片标注";
            ed.FinishText(true);
            ed.Undo();
            textOk &= ed.notes.Count == 1 && ed.notes[0].Text == "待修改";
            ed.SelectMode("文字");
            ed.OpenText(ed.notes[0].Box, 0);
            ed.input.Text = "图片标注";
            ed.grip = 4;
            ed.grab = new Point(330, 18);
            ed.beforeDrag = ed.draft.Box;
            ed.TextMove(new MouseEventArgs(MouseButtons.Left, 1, 345, 22, 0));
            ed.TextUp();
            textOk &= ed.draft.Box.X == 345;
            ed.Update();
            using (var screenshot = new Bitmap(ed.Width, ed.Height))
            {
                ed.DrawToBitmap(screenshot, ed.ClientRectangle);
                screenshot.Save(Path.Combine(folder, "inline-test.png"), ImageFormat.Png);
            }
            ed.FinishText(true);
            ed.ScaleTo(1.5);
            ed.SelectMode("文字");
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 534, 45, 0));
            textOk &= ed.draft != null && ed.input.Text == "图片标注";
            ed.input.Text = "第一行\r\n第二行";
            ed.FinishText(true);
            ed.ScaleTo(1);
            ed.SelectMode("文字");
            ed.OpenText(ed.notes[0].Box, 0);
            var right = ed.input.Right + 5;
            var bottom = ed.input.Bottom + 5;
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, right, bottom, 0));
            ed.ContinueStroke(null, new MouseEventArgs(MouseButtons.Left, 1, right - 75, bottom + 15, 0));
            ed.EndStroke(null, new MouseEventArgs(MouseButtons.Left, 1, right - 75, bottom + 15, 0));
            textOk &= ed.draft.Box.Width == 178 && ed.draft.Text.Contains("第二行");
            ed.FinishText(false);
            ed.Undo();
            ed.SelectMode("打码");
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 327, 10, 0));
            ed.EndStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 608, 75, 0));
            textOk &= ed.notes.Count == 0;
            ed.Undo();
            textOk &= ed.notes.Count == 1 && ed.notes[0].Text == "图片标注";
            var file = Path.Combine(folder, "editor-output.png");
            using (var img = ed.Composite()) img.Save(file, ImageFormat.Png);
            bool output = false;
            using (var saved = new Bitmap(file)) output =
                saved.Width == 620 && saved.GetPixel(25, 85).R > 210 && saved.GetPixel(25, 85).G < 180;
            ed.Command("箭头");
            ed.Command("画笔");
            bool manual = !ed.shades.Visible;
            ed.shades.ink = ed.ink;
            ed.Update();
            bool ghostOK;
            using (var preview = new DragPreview(ed.pic))
            {
                ghostOK = preview.Width <= 180 && preview.Height <= 120;
            }
            var work = new Rectangle(-1600, 0, 1600, 900);
            var released = DragPreview.Restore(new Point(-2, 889), ed.Size, work);
            ghostOK &= work.Contains(new Rectangle(released, ed.Size)) &&
                       DragPreview.Cancel(false, 1, false) && DragPreview.Cancel(true, 9, false) &&
                       DragPreview.Cancel(false, 8, true) && !DragPreview.Cancel(false, 9, false) &&
                       !DragPreview.Cancel(false, 8, false);
            using (var bmp = new Bitmap(ed.Width + 30, ed.Height + 146))
            {
                using (var g = Graphics.FromImage(bmp)) g.Clear(Color.FromArgb(21, 22, 25));
                ed.DrawToBitmap(bmp, new Rectangle(15, 12, ed.Width, ed.Height));
                ed.tools.DrawToBitmap(bmp, new Rectangle(15 + ed.Width - ed.tools.Width, ed.Height + 21,
                                                         ed.tools.Width, ed.tools.Height));
                using (var compact =
                           bmp.Clone(new Rectangle(0, 0, bmp.Width, ed.Height + 86), bmp.PixelFormat))
                    compact.Save(Path.Combine(folder, "editor-compact.png"), ImageFormat.Png);
                ed.shades.DrawToBitmap(bmp, new Rectangle(15 + (ed.Width - ed.shades.Width) / 2,
                                                          ed.Height + 78, ed.shades.Width, ed.shades.Height));
                bmp.Save(Path.Combine(folder, "editor-test.png"), ImageFormat.Png);
            }
            var screen = new Rectangle(-1920, 0, 1920, 1080);
            bool aligned = true;
            foreach (var r in new[] { new Rectangle(-1918, 8, 72, 61), new Rectangle(-500, 960, 400, 120) })
            {
                var toolbar = new Rectangle(Palette.ToolPosition(r, screen, ed.tools.Size), ed.tools.Size);
                aligned &= screen.Contains(toolbar) && !toolbar.IntersectsWith(r);
            }
            bool rightCancel = DragPreview.Cancel(false, 11, false) &&
                               DragPreview.ReturnToOrigin(false, 11) &&
                               DragPreview.ReturnToOrigin(false, 3) &&
                               !DragPreview.ReturnToOrigin(false, 1) && !DragPreview.ReturnToOrigin(false, 9);
            bool syncedBeforeRepeat = synced && copies == 14;
            ed.tools.TestDoubleClick(0);
            int countBefore = ed.history.Count;
            for (int n = 0; n < 2; n++)
            {
                ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 20, 20 + n * 60, 0));
                ed.EndStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 120, 60 + n * 60, 0));
            }
            bool repeat = ed.continuous && ed.mode == "方框" && ed.history.Count == countBefore + 2;
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0));
            repeat &= !ed.continuous && ed.mode == "";
            ed.tools.TestDoubleClick(5);
            ed.OpenText(new Rectangle(8, 8, 200, 50), -1);
            ed.input.Text = "测试";
            ed.FinishText(true);
            repeat &= ed.mode == "文字" && ed.continuous;
            ed.Command("文字");
            repeat &= ed.mode == "";
            ed.Command("文字");
            ed.OpenText(new Rectangle(12, 12, 100, 36), -1);
            ed.input.Text = "拖动";
            ed.BeginStroke(null, new MouseEventArgs(MouseButtons.Left, 1, 255, 150, 0));
            bool directMove = ed.testMove && ed.mode == "" && ed.draft == null &&
                              ed.notes[ed.notes.Count - 1].Text == "拖动";
            return "TextToMove " + directMove + " Single " + (once && autoExit) + " Repeat " + repeat +
                   " AutoCopy " + syncedBeforeRepeat + " Copies " + copies + " InlineText " + textOk +
                   " RightCancel " + rightCancel + " ManualColor " + manual + " Preview " + ghostOK +
                   " NoScroll " +
                   (!ed.viewport.HorizontalScroll.Visible && !ed.viewport.VerticalScroll.Visible) + " PNG " +
                   output + " Scale " + scaled + " Marks " + marks + " Undo " + undo + " Origin " + original +
                   " Toolbar " + aligned;
        }
    }
    void Remember()
    {
        int limit = (int)Math.Max(1, Math.Min(12, 96000000L / (pic.Width * 4L * pic.Height)));
        while (history.Count >= limit)
        {
            history[0].Dispose();
            history.RemoveAt(0);
            priorNotes.RemoveAt(0);
        }
        priorNotes.Add(new List<Note>(notes));
        history.Add((Bitmap)pic.Clone());
        Title();
    }
    void Undo()
    {
        if (history.Count == 0)
            return;
        notes = priorNotes[priorNotes.Count - 1];
        priorNotes.RemoveAt(priorNotes.Count - 1);
        pic.Dispose();
        pic = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        AutoCopy();
        Title();
        sheet.Invalidate();
    }
    void PaintMark(Graphics g, bool preview)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = Rectangle.FromLTRB(Math.Min(start.X, last.X), Math.Min(start.Y, last.Y),
                                   Math.Max(start.X, last.X) + 1, Math.Max(start.Y, last.Y) + 1);
        using (var p = new Pen(ink, stroke))
        {
            p.LineJoin = LineJoin.Round;
            switch (mode)
            {
            case "方框":
                g.DrawRectangle(p, r);
                break;
            case "圆圈":
                g.DrawEllipse(p, r);
                break;
            case "画笔":
                if (line.Count > 1)
                    g.DrawLines(p, line.ToArray());
                break;
            case "箭头":
                using (var cap = new AdjustableArrowCap(5, 6, true))
                {
                    p.CustomEndCap = cap;
                    g.DrawLine(p, start, last);
                }
                break;
            case "打码":
                if (preview)
                {
                    p.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(p, r);
                    break;
                }
                int step = Math.Max(12, (int)(15 / zoom));
                using (var small = new Bitmap(Math.Max(1, r.Width / step), Math.Max(1, r.Height / step)))
                {
                    using (var temp = Graphics.FromImage(small))
                    {
                        temp.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        temp.DrawImage(pic, new Rectangle(Point.Empty, small.Size), r, GraphicsUnit.Pixel);
                    }
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(small, r, 0, 0, small.Width, small.Height, GraphicsUnit.Pixel);
                }
                break;
            }
        }
    }
    Action<Bitmap> testSink;
    readonly Timer glow = new Timer { Interval = 240 };
    void AutoCopy()
    {
        if (privacy)
            return;
        try
        {
            using (var image = Composite())
            {
                if (testSink != null)
                {
                    testSink(image);
                    return;
                }
                Clipboard.SetImage(image);
            }
            BackColor = Color.FromArgb(144, 225, 215);
            glow.Stop();
            glow.Start();
        }
        catch (Exception ex)
        {
            BackColor = Color.Salmon;
            tips.Show("复制失败，剪贴板可能仍有旧图。请按 Ctrl + C 重试。" + ex.Message, this, 8, 8, 4000);
        }
    }
    void Copy()
    {
        try
        {
            using (var image = Composite())
            {
                if (testSink != null)
                {
                    testSink(image);
                    return;
                }
                Clipboard.SetImage(image);
            }
            tips.Show("已复制图片", this, 10, 10, 1000);
        }
        catch (Exception ex)
        {
            Error(ex);
        }
    }
    void Save()
    {
        using (var d = new SaveFileDialog {
            Filter = "PNG|*.png", FileName = "Shade-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png"
        }) if (d.ShowDialog(this) == DialogResult.OK)
        try
        {
            using (var image = Composite()) image.Save(d.FileName, ImageFormat.Png);
        }
        catch (Exception ex)
        {
            Error(ex);
        }
    }
    void Error(Exception ex)
    {
        MessageBox.Show(this, ex.Message, "Shade");
    }
    // Private drags never advertise a file, including when a target rejects the drop.
    DataObject DragData(Bitmap image, MemoryStream png, ref string path)
    {
        var data = new DataObject();
        if (privacy)
        {
            image.Save(png, ImageFormat.Png);
            png.Position = 0;
            data.SetData("PNG", false, png);
        }
        else
        {
            path = Path.Combine(Path.GetTempPath(), "shade-" + Guid.NewGuid().ToString("N") + ".png");
            image.Save(path, ImageFormat.Png);
            data.SetData(DataFormats.FileDrop, new[] { path });
        }
        data.SetImage(image);
        return data;
    }
    void ExportDrag()
    {
        string path = null;
        bool sent = false;
        try
        {
            using (var image = Composite()) using (var png = privacy ? new MemoryStream() : null)
            {
                var data = DragData(image, png, ref path);
                var original = Location;
                bool restoreOrigin = false;
                Point release = Cursor.Position;
                using (var ghost = new DragPreview(image))
                {
                    GiveFeedbackEventHandler follow = (s, e) => ghost.Follow();
                    QueryContinueDragEventHandler check = (s, e) =>
                    {
                        release = Cursor.Position;
                        restoreOrigin = DragPreview.ReturnToOrigin(e.EscapePressed, e.KeyState);
                        if (DragPreview.Cancel(e.EscapePressed, e.KeyState,
                                               (e.KeyState & 1) == 0 && DragPreview.OnDesktop(release)))
                            e.Action = DragAction.Cancel;
                    };
                    sheet.QueryContinueDrag += check;
                    sheet.GiveFeedback += follow;
                    try
                    {
                        tools.Hide();
                        Hide();
                        ghost.Show();
                        sent = sheet.DoDragDrop(data, DragDropEffects.Copy) == DragDropEffects.Copy;
                    }
                    finally
                    {
                        sheet.QueryContinueDrag -= check;
                        sheet.GiveFeedback -= follow;
                        ghost.Hide();
                        if (!sent)
                        {
                            Location = privacy || restoreOrigin
                                           ? original
                                           : DragPreview.Restore(release, Size,
                                                                 Screen.FromPoint(release).WorkingArea);
                            Show();
                            AlignTools();
                            Glass.Prepare(tools);
                            tools.Show(this);
                            Activate();
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Error(ex);
        }
        if (sent)
        {
            if (privacy)
            {
                Close();
                return;
            }
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Cleanup(path);
            var timer = new Timer { Interval = 120000 };
            timer.Tick += (s, e) =>
            {
                timer.Dispose();
                Cleanup(path);
            };
            timer.Start();
            Close();
        }
        else
            Cleanup(path);
    }
    static void Cleanup(string path)
    {
        try
        {
            if (path != null)
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (editFont != null)
                editFont.Dispose();
            glow.Dispose();
            animation.Dispose();
            shades.Dispose();
            tips.Dispose();
            if (tools != null)
                tools.Dispose();
            pic.Dispose();
            foreach (var b in history)
                b.Dispose();
        }
        base.Dispose(disposing);
    }
}

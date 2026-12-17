using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

static class Login
{
    public static readonly string Link =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ShadeLauncher.lnk");
    public static void Set(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(Link))
                File.Delete(Link);
            return;
        }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic shortcut = shell.CreateShortcut(Link);
        shortcut.TargetPath = Application.ExecutablePath;
        shortcut.WorkingDirectory = Application.StartupPath;
        shortcut.Arguments = "--login";
        shortcut.Description = "Shade";
        shortcut.Save();
    }
}
static class Glass
{
    public static readonly Color Base = Color.FromArgb(23, 24, 29);
    public static GraphicsPath Round(int w, int h, int r)
    {
        var p = new GraphicsPath();
        int d = r * 2;
        p.AddArc(0, 0, d, d, 180, 90);
        p.AddArc(w - d, 0, d, d, 270, 90);
        p.AddArc(w - d, h - d, d, d, 0, 90);
        p.AddArc(0, h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    public static void Style(Form f)
    {
        f.BackColor = Base;
        f.ForeColor = Color.WhiteSmoke;
        using (var p = Round(f.Width, f.Height, 12)) f.Region = new Region(p);
    }
    public static Bitmap FrostFrame(Bitmap raw, int radius, int opacity)
    {
        var output = new Bitmap(raw.Width, raw.Height);
        using (var low = new Bitmap(Math.Max(2, raw.Width / radius),
                                    Math.Max(2, raw.Height / radius))) using (var g =
                                                                                  Graphics.FromImage(output))
        {
            using (var dst = Graphics.FromImage(low))
            {
                dst.InterpolationMode = InterpolationMode.HighQualityBilinear;
                dst.DrawImage(raw, 0, 0, low.Width, low.Height);
            }
            g.Clear(Base);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(low, 0, 0, raw.Width, raw.Height);
            using (var veil = new SolidBrush(Color.FromArgb(opacity, 19, 20, 24)))
                g.FillRectangle(veil, 0, 0, raw.Width, raw.Height);
            using (var light = new LinearGradientBrush(
                       new Rectangle(0, 0, raw.Width, raw.Height), Color.FromArgb(12, 210, 221, 255),
                       Color.Transparent, 90f)) g.FillRectangle(light, 0, 0, raw.Width, raw.Height);
        }
        return output;
    }
    public static Bitmap Backdrop(Rectangle area)
    {
        using (var raw = new Bitmap(area.Width, area.Height))
        {
            using (var src = Graphics.FromImage(raw))
            {
                try
                {
                    src.CopyFromScreen(area.Location, Point.Empty, area.Size);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    src.Clear(Base);
                }
            }
            return FrostFrame(raw, 22, 189);
        }
    }
    public static void Prepare(Form form)
    {
        if (form.Opacity == 0)
            return;
        var old = form.BackgroundImage;
        form.BackgroundImage = Backdrop(form.Bounds);
        if (old != null)
            old.Dispose();
    }
    public static void Menu(ToolStripDropDown menu)
    {
        menu.BackColor = Base;
        menu.ForeColor = Color.WhiteSmoke;
        menu.Font = new Font("Microsoft YaHei UI", 9.5f);
        var renderer = new NightMenu();
        menu.Renderer = renderer;
        menu.Opening += (s, e) =>
        {
            renderer.Reset();
            // Sample a small area around the popup anchor before the menu covers it.
            var pt = Cursor.Position;
            var wa = Screen.FromPoint(pt).Bounds;
            var bounds = Rectangle.Intersect(wa, new Rectangle(pt.X - 410, pt.Y - 640, 820, 1280));
            if (bounds.Width > 0 && bounds.Height > 0)
            {
                renderer.Area = bounds;
                renderer.Mist = Backdrop(bounds);
            }
        };
        menu.Closed += (s, e) => renderer.Reset();
        menu.Padding = new Padding(4, 6, 4, 6);
        menu.SizeChanged += (s, e) =>
        {
            if (menu.Height > 24)
                using (var p = Round(menu.Width, menu.Height, 11)) menu.Region = new Region(p);
        };
        foreach (ToolStripItem i in menu.Items)
        {
            i.ForeColor = Color.WhiteSmoke;
            i.Padding = new Padding(1, 5, 6, 5);
            var m = i as ToolStripMenuItem;
            if (m != null && m.HasDropDownItems)
                Menu(m.DropDown);
        }
    }
    sealed class NightMenu : ToolStripProfessionalRenderer
    {
        public Bitmap Mist;
        public Rectangle Area;
        public void Reset()
        {
            if (Mist != null)
            {
                Mist.Dispose();
                Mist = null;
            }
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Base);
            if (Mist == null)
                return;
            var origin = e.ToolStrip.PointToScreen(Point.Empty);
            e.Graphics.DrawImageUnscaled(Mist, Area.Left - origin.X, Area.Top - origin.Y);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var p = Round(e.ToolStrip.Width - 1, e.ToolStrip.Height - 1, 11))
                e.Graphics.DrawPath(Pens.DimGray, p);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.Silver;
            base.OnRenderArrow(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using (var pen = new Pen(Color.LightSkyBlue, 2))
            {
                int y = e.Item.Height / 2;
                e.Graphics.DrawLines(pen,
                                     new[] { new Point(5, y), new Point(9, y + 4), new Point(16, y - 4) });
            }
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected)
                using (var p = Round(e.Item.Width - 1, e.Item.Height - 1, 7)) using (
                    var b = new SolidBrush(Color.FromArgb(54, 58, 68))) e.Graphics.FillPath(b, p);
        }
    }
}
sealed class Swatches : Form
{
    readonly Color[] colors = {
        Color.FromArgb(31, 178, 255), Color.FromArgb(83, 212, 135), Color.Gold,  Color.FromArgb(255, 145, 50),
        Color.FromArgb(255, 82, 76),  Color.MediumPurple,           Color.White, Color.FromArgb(44, 45, 51)
    };
    public int weight = 1;
    public Color ink;
    public Action Changed;
    protected override bool ShowWithoutActivation
    {
        get {
            return true;
        }
    }
    protected override CreateParams CreateParams
    {
        get {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000;
            return cp;
        }
    }
    public Swatches()
    {
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(374, 48);
        Glass.Style(this);
        Cursor = Cursors.Hand;
        MouseDown += (s, e) =>
        {
            if (e.X < 8 || e.X > 365)
                return;
            if (e.X < 104)
                weight = (e.X - 8) / 32;
            else if (e.X >= 110)
                ink = colors[(e.X - 110) / 32];
            else
                return;
            Invalidate();
            Changed();
        };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < 3; i++)
        {
            int r = 3 + i * 2;
            g.FillEllipse(i == weight ? Brushes.LightSkyBlue : Brushes.Gray, 24 + 32 * i - r, 24 - r, r * 2,
                          r * 2);
        }
        g.DrawLine(Pens.DimGray, 105, 13, 105, 35);
        for (int i = 0; i < colors.Length; i++)
        {
            int x = 116 + i * 32;
            using (var b = new SolidBrush(colors[i])) g.FillRectangle(b, x, 14, 20, 20);
            if (ink.ToArgb() == colors[i].ToArgb())
                g.DrawRectangle(Pens.White, x - 3, 11, 26, 26);
        }
        using (var p = Glass.Round(Width - 1, Height - 1, 12)) g.DrawPath(Pens.DimGray, p);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && BackgroundImage != null)
            BackgroundImage.Dispose();
        base.Dispose(disposing);
    }
}

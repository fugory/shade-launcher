using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class Palette : Form
{
    readonly string[] names = { "方框", "圆圈", "箭头", "画笔", "打码",
                                "文字", "颜色", "撤销", "保存", "关闭" };
    readonly ToolTip tips = new ToolTip { InitialDelay = 250, ReshowDelay = 100 };
    readonly int[] xs = new int[10];
    readonly Action<string> action;
    readonly bool privacy;
    int hot = -1;
    public string Selected = "";
    public Color Ink;
    public bool CanUndo, Continuous;
    readonly Action<string> repeat;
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
    public Palette(Action<string> act, Action<string> repeatAction, bool privacy = false)
    {
        this.privacy = privacy;
        repeat = repeatAction;
        SetStyle(ControlStyles.StandardDoubleClick, true);
        action = act;
        Text = "Shade 工具";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Glass.Base;
        int x = privacy ? 52 : 8;
        for (int i = 0; i < names.Length; i++)
        {
            if (i == 7 || i == 8)
                x += 13;
            xs[i] = x;
            x += 36;
        }
        ClientSize = new Size(x + 8, 50);
        using (var path = Round(0, 0, Width, Height, 13)) Region = new Region(path);
        MouseMove += (s, e) =>
        {
            int n = Hit(e.Location);
            if (n == hot)
                return;
            hot = n;
            Cursor = n < 0 ? Cursors.Default : Cursors.Hand;
            tips.SetToolTip(this, n == -2 ? "隐私截图 · 不自动复制 · Ctrl 拖出会生成临时 PNG"
                                  : n < 0 ? ""
                                          : names[n] + (n < 6    ? "  ·  双击连续使用"
                                                        : n == 7 ? "  Ctrl + Z"
                                                        : n == 8 ? "  Ctrl + S"
                                                                 : ""));
            Invalidate();
        };
        MouseLeave += (s, e) =>
        {
            hot = -1;
            Invalidate();
        };

        MouseDoubleClick += (s, e) =>
        {
            int n = Hit(e.Location);
            if (n >= 0 && n < 6 && e.Button == MouseButtons.Left)
                repeat(names[n]);
        };
        MouseClick += (s, e) =>
        {
            int n = Hit(e.Location);
            if (n >= 0 && e.Button == MouseButtons.Left)
                action(names[n]);
        };
    }
    internal void TestDoubleClick(int index)
    {
        var pt = xs[index] + 18;
        OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, pt, 25, 0));
        OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, pt, 25, 0));
    }
    int Hit(Point p)
    {
        if (privacy && p.X < 45)
            return -2;
        for (int n = 0; n < xs.Length; n++)
            if (new Rectangle(xs[n], 5, 36, 40).Contains(p))
                return n;
        return -1;
    }
    public static Point ToolPosition(Rectangle image, Rectangle screen, Size size)
    {
        int x = Math.Max(screen.Left, Math.Min(image.Right - size.Width, screen.Right - size.Width));
        int y = image.Bottom + 9;
        if (y + size.Height > screen.Bottom)
            y = image.Top - size.Height - 9;
        if (y < screen.Top)
            y = screen.Bottom - size.Height - 9;
        return new Point(x, Math.Max(screen.Top, Math.Min(y, screen.Bottom - size.Height)));
    }
    static GraphicsPath Round(int x, int y, int w, int h, int r)
    {
        int d = r * 2;
        var p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var rim = new LinearGradientBrush(
                   ClientRectangle, Color.FromArgb(132, 239, 244, 255), Color.FromArgb(47, 225, 232, 255),
                   90f)) using (var edge = new Pen(rim)) using (var outline =
                                                                    Round(0, 0, Width - 1, Height - 1, 13))
        {
            g.DrawPath(edge, outline);
            foreach (int n in new[] { 7, 8 })
                g.DrawLine(edge, xs[n] - 7, 14, xs[n] - 7, 36);
        }
        if (privacy)
        {
            using (var p = new Pen(Color.FromArgb(131, 225, 209), 1.8f))
            {
                g.DrawArc(p, 20, 14, 10, 12, 180, 180);
                using (var r = Round(17, 20, 16, 13, 3)) g.DrawPath(p, r);
                g.DrawLine(p, 25, 25, 25, 28);
            }
            using (var p = new Pen(Color.FromArgb(68, 255, 255, 255))) g.DrawLine(p, 45, 14, 45, 36);
        }
        for (int i = 0; i < xs.Length; i++)
        {
            bool active = Selected == names[i];
            int x = xs[i];
            if (active || hot == i)
                using (var path = Round(x + 1, 8, 34, 34, 9)) using (
                    var bg = new SolidBrush(active ? Color.FromArgb(94, 103, 165, 235)
                                                   : Color.FromArgb(38, 245, 248, 255))) g.FillPath(bg, path);
            Color c = active               ? Color.FromArgb(146, 207, 255)
                      : i == 9             ? Color.FromArgb(250, 132, 125)
                      : i == 7 && !CanUndo ? Color.DimGray
                                           : Color.FromArgb(221, 224, 230);
            var state = g.Save();
            g.TranslateTransform(x + 6, 13);
            using (var p = new Pen(c, 1.75f)) using (var b = new SolidBrush(c))
            {
                p.LineJoin = LineJoin.Round;
                p.StartCap = p.EndCap = LineCap.Round;
                Action<int, int, int, int> l = (a, y, u, v) => g.DrawLine(p, a, y, u, v);
                switch (i)
                {
                case 0:
                    using (var r = Round(3, 4, 18, 16, 3)) g.DrawPath(p, r);
                    break;
                case 1:
                    g.DrawEllipse(p, 3, 3, 18, 18);
                    break;
                case 2:
                    l(4, 20, 20, 4);
                    l(9, 4, 20, 4);
                    l(20, 4, 20, 15);
                    break;
                case 3:
                    g.DrawPolygon(p, new[] { new Point(3, 20), new Point(5, 14), new Point(16, 3),
                                             new Point(21, 8), new Point(10, 19) });
                    l(13, 6, 18, 11);
                    break;
                case 4:
                    for (int a = 0; a < 4; a++)
                        for (int j = 0; j < 4; j++)
                            if ((a + j) % 2 == 0)
                                g.FillRectangle(b, 4 + a * 4, 4 + j * 4, 4, 4);
                    g.DrawRectangle(p, 4, 4, 16, 16);
                    break;
                case 5:
                    l(4, 5, 20, 5);
                    l(4, 5, 4, 8);
                    l(20, 5, 20, 8);
                    l(12, 5, 12, 20);
                    l(8, 20, 16, 20);
                    break;
                case 6:
                    using (var fill = new SolidBrush(Ink)) g.FillEllipse(fill, 4, 4, 16, 16);
                    g.DrawEllipse(p, 4, 4, 16, 16);
                    break;
                case 7:
                    l(3, 9, 8, 4);
                    l(3, 9, 8, 14);
                    l(3, 9, 14, 9);
                    g.DrawArc(p, 9, 9, 11, 11, -90, 180);
                    l(9, 20, 14, 20);
                    break;
                case 8:
                    l(12, 3, 12, 15);
                    l(6, 10, 12, 16);
                    l(12, 16, 18, 10);
                    l(4, 16, 4, 20);
                    l(4, 20, 20, 20);
                    l(20, 20, 20, 16);
                    break;
                case 9:
                    l(5, 5, 19, 19);
                    l(5, 19, 19, 5);
                    break;
                }
            }
            g.Restore(state);
            if (active && Continuous)
            {
                g.FillEllipse(Brushes.LightSkyBlue, x + 25, 9, 5, 5);
                g.FillEllipse(Brushes.LightSkyBlue, x + 31, 9, 5, 5);
            }
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tips.Dispose();
            if (BackgroundImage != null)
                BackgroundImage.Dispose();
        }
        base.Dispose(disposing);
    }
}

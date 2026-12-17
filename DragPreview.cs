using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

sealed class DragPreview : Form
{
    [DllImport("user32")]
    static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32")]
    static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, StringBuilder name, int length);
    public static bool ReturnToOrigin(bool escape, int keys)
    {
        const int MK_RBUTTON = 2;
        return (keys & MK_RBUTTON) != 0 || escape;
    }
    public static bool Cancel(bool escape, int keys, bool desktop)
    {
        bool held = (keys & 1) != 0, ctrl = (keys & 8) != 0;
        return ReturnToOrigin(escape, keys) || (held && !ctrl) || (!held && desktop);
    }
    public static bool OnDesktop(Point pt)
    {
        var root = GetAncestor(WindowFromPoint(pt), 2);
        var name = new StringBuilder(128);
        GetClassName(root, name, name.Capacity);
        return name.ToString() == "Progman" || name.ToString() == "WorkerW";
    }
    protected override bool ShowWithoutActivation
    {
        get {
            return true;
        }
    }
    protected override CreateParams CreateParams
    {
        get {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x20 | 0x80;
            return p;
        }
    }
    public DragPreview(Bitmap source)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        Opacity = .88;
        AutoScaleMode = AutoScaleMode.None;
        double z = Math.Min(1, Math.Min(176.0 / source.Width, 116.0 / source.Height));
        int w = Math.Max(1, (int)Math.Round(source.Width * z)),
            h = Math.Max(1, (int)Math.Round(source.Height * z));
        var thumb = new Bitmap(Math.Max(20, w + 4), Math.Max(20, h + 4));
        using (var g = Graphics.FromImage(thumb))
        {
            g.Clear(Color.FromArgb(39, 40, 45));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, (thumb.Width - w) / 2, (thumb.Height - h) / 2, w, h);
            using (var edge = Glass.Round(thumb.Width - 1, thumb.Height - 1, 8))
                g.DrawPath(Pens.Silver, edge);
        }
        ClientSize = thumb.Size;
        BackgroundImage = thumb;
        using (var clip = Glass.Round(Width, Height, 8)) Region = new Region(clip);
        Follow();
    }
    public void Follow()
    {
        var p = Cursor.Position;
        var b = Screen.FromPoint(p).Bounds;
        Location = new Point(p.X + Width + 18 <= b.Right ? p.X + 16 : p.X - Width - 16,
                             p.Y + Height + 22 <= b.Bottom ? p.Y + 20 : p.Y - Height - 20);
    }
    public static Point Restore(Point pt, Size size, Rectangle area)
    {
        return new Point(Math.Max(area.Left, Math.Min(pt.X - size.Width / 2, area.Right - size.Width)),
                         Math.Max(area.Top, Math.Min(pt.Y - size.Height / 2, area.Bottom - size.Height)));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && BackgroundImage != null)
        {
            var b = BackgroundImage;
            BackgroundImage = null;
            b.Dispose();
        }
        base.Dispose(disposing);
    }
}
static class Pinch
{
    [StructLayout(LayoutKind.Sequential)]
    struct Gesture
    {
        public uint size, flags, id;
        public IntPtr target;
        public short x, y;
        public uint instance, sequence;
        public ulong arguments;
        public uint extra;
    }
    [DllImport("user32")]
    static extern bool GetGestureInfo(IntPtr h, ref Gesture g);
    [DllImport("user32")]
    static extern bool CloseGestureInfoHandle(IntPtr h);
    public static bool Process(IntPtr handle, ref uint distance, Action<double, Point> zoom)
    {
        var g = new Gesture { size = (uint)Marshal.SizeOf(typeof(Gesture)) };
        if (!GetGestureInfo(handle, ref g) || g.id != 3)
            return false;
        try
        {
            uint current = (uint)g.arguments;
            if ((g.flags & 1) == 0 && distance > 0 && current > 0)
                zoom((double)current / distance, new Point(g.x, g.y));
            distance = (g.flags & 4) != 0 ? 0 : current;
            return true;
        }
        finally
        {
            CloseGestureInfoHandle(handle);
        }
    }
}

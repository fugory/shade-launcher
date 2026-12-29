using System;
using System.Runtime.InteropServices;

// Capture only the panel rectangle, excluding Shade, into a reusable native B,G,R,X buffer (verified against
// primary colours).
sealed class BackdropReader : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int L, T, R, B;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public uint Width, Height;
        public Guid Format;
        public uint Stride, Offset;
        public UIntPtr Size;
    }
    delegate bool Frame(IntPtr h, IntPtr src, Header source, IntPtr dst, Header dest, Rect u, Rect c,
                        IntPtr dirty);
    [DllImport("Magnification.dll")]
    static extern bool MagInitialize();
    [DllImport("Magnification.dll")]
    static extern bool MagUninitialize();
    [DllImport("Magnification.dll")]
    static extern bool MagSetWindowSource(IntPtr h, Rect rect);
    [DllImport("Magnification.dll")]
    static extern bool MagSetWindowFilterList(IntPtr h, int mode, int count, IntPtr[] windows);
    [DllImport("Magnification.dll")]
    static extern bool MagSetImageScalingCallback(IntPtr h, Frame cb);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w,
                                        int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr arg);
    [DllImport("user32.dll")]
    static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")]
    static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr region, uint flags);
    [DllImport("user32.dll")]
    static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int command);
    IntPtr host, mag, window;
    bool active;
    internal void Pause()
    {
        if (active)
            ShowWindow(host, 0);
        active = false;
        Pixels = null;
    }
    readonly Frame callback;
    bool initialized, reading, received;
    internal byte[] Pixels;
    internal int Width, Height, Stride;
    internal BackdropReader(IntPtr panel)
    {
        window = panel;
        callback = Copy;
        initialized = MagInitialize();
        if (!initialized)
            return;
        const int noActivateTool = 0x080800A0;
        host = CreateWindowEx(noActivateTool, "Static", "", unchecked((int)0x80000000), 0, 0, 1, 1,
                              IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (host == IntPtr.Zero)
            return;
        SetLayeredWindowAttributes(host, 0, 0, 2);
        mag = CreateWindowEx(0, "Magnifier", "", 0x50000000, 0, 0, 1, 1, host, IntPtr.Zero, IntPtr.Zero,
                             IntPtr.Zero);
        if (mag != IntPtr.Zero && (!MagSetImageScalingCallback(mag, callback) ||
                                   !MagSetWindowFilterList(mag, 0, 1, new[] { panel })))
        {
            DestroyWindow(mag);
            mag = IntPtr.Zero;
        }
    }
    bool Copy(IntPtr h, IntPtr src, Header source, IntPtr dst, Header dest, Rect u, Rect c, IntPtr dirty)
    {
        if (!reading || src == IntPtr.Zero || source.Width != Width || source.Height != Height ||
            source.Stride < Width * 4)
            return true;
        Stride = checked((int)source.Stride);
        int bytes = checked(Stride * Height);
        if (Pixels == null || Pixels.Length != bytes)
            Pixels = new byte[bytes];
        Marshal.Copy(IntPtr.Add(src, (int)source.Offset), Pixels, 0, bytes);
        received = true;
        return true;
    }
    internal bool Read(int x, int y, int w, int h)
    {
        if (mag == IntPtr.Zero || w < 1 || h < 1)
            return false;
        if (!active)
        {
            ShowWindow(host, 4);
            active = true;
        }
        if (w != Width || h != Height)
        {
            Width = w;
            Height = h;
            SetWindowPos(host, IntPtr.Zero, 0, 0, w, h, 0x16);
            SetWindowPos(mag, IntPtr.Zero, 0, 0, w, h, 0x16);
        }
        // Refresh after the panel is visible; a filter registered while hidden can be stale.
        if (!MagSetWindowFilterList(mag, 0, 1, new[] { window }))
            return false;
        received = false;
        reading = true;
        try
        {
            if (!MagSetWindowSource(mag, new Rect { L = x, T = y, R = x + w, B = y + h }))
                return false;
            if (!received)
                RedrawWindow(mag, IntPtr.Zero, IntPtr.Zero, 0x101);
            return received;
        }
        finally
        {
            reading = false;
        }
    }
    public void Dispose()
    {
        if (host != IntPtr.Zero)
        {
            DestroyWindow(host);
            host = mag = IntPtr.Zero;
        }
        if (initialized)
        {
            MagUninitialize();
            initialized = false;
        }
        Pixels = null;
    }
}

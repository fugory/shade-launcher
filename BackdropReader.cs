using System;
using System.Runtime.InteropServices;

// Exclude Shade and expose only the requested panel rectangle as B,G,R,X.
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
        Pixels = framePixels = dragPixels = null;
        capturedAt = 0;
    }
    readonly Frame callback;
    bool initialized, reading, received;
    internal byte[] Pixels;
    internal int Width, Height, Stride;
    byte[] framePixels, dragPixels;
    int frameWidth, frameHeight, frameStride, frameX, frameY;
    long capturedAt;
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
        if (!reading || src == IntPtr.Zero || source.Width != frameWidth || source.Height != frameHeight ||
            source.Stride < frameWidth * 4)
            return true;
        frameStride = checked((int)source.Stride);
        int bytes = checked(frameStride * frameHeight);
        if (framePixels == null || framePixels.Length != bytes)
            framePixels = new byte[bytes];
        Marshal.Copy(IntPtr.Add(src, (int)source.Offset), framePixels, 0, bytes);
        received = true;
        return true;
    }
    internal bool Read(int x, int y, int w, int h, bool dragging)
    {
        Width = w;
        Height = h;
        if (dragging && ReadDragRegion(x, y, w, h))
            return true;

        // Always sample afresh on release. Also fall back to the original
        // rectangle if the larger capture fails at a display boundary.
        capturedAt = 0;
        if (!Capture(x, y, w, h))
            return false;
        Pixels = framePixels;
        Stride = frameStride;
        return true;
    }
    bool ReadDragRegion(int x, int y, int w, int h)
    {
        // Keep the scene in screen coordinates for up to 50 ms, cropping
        // at the current pointer position on every move, including reversals.
        const int padX = 96, padY = 48;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (capturedAt == 0 || now - capturedAt >= System.Diagnostics.Stopwatch.Frequency / 20 ||
            frameWidth != w + 2 * padX || frameHeight != h + 2 * padY ||
            x < frameX || y < frameY || x + w > frameX + frameWidth || y + h > frameY + frameHeight)
        {
            capturedAt = 0;
            var desktop = System.Windows.Forms.SystemInformation.VirtualScreen;
            int width = w + 2 * padX, height = h + 2 * padY;
            if (width > desktop.Width || height > desktop.Height ||
                x < desktop.Left || y < desktop.Top || x + w > desktop.Right || y + h > desktop.Bottom)
                return false;
            frameX = Math.Max(desktop.Left, Math.Min(x - padX, desktop.Right - width));
            frameY = Math.Max(desktop.Top, Math.Min(y - padY, desktop.Bottom - height));
            if (!Capture(frameX, frameY, width, height))
                return false;
            capturedAt = now;
        }
        Stride = w * 4;
        if (dragPixels == null || dragPixels.Length != Stride * h)
            dragPixels = new byte[Stride * h];
        int start = (y - frameY) * frameStride + (x - frameX) * 4;
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(framePixels, start + row * frameStride, dragPixels, row * Stride, Stride);
        Pixels = dragPixels;
        return true;
    }
    bool Capture(int x, int y, int w, int h)
    {
        if (mag == IntPtr.Zero || w < 1 || h < 1)
            return false;
        if (!active)
        {
            ShowWindow(host, 4);
            active = true;
        }
        if (w != frameWidth || h != frameHeight)
        {
            frameWidth = w;
            frameHeight = h;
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
        Pixels = framePixels = dragPixels = null;
        capturedAt = 0;
    }
}

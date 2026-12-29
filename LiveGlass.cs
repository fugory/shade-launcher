using System;
using W = System.Windows;
using M = System.Windows.Media;

partial class Shade
{
    BackdropReader reader;
    bool blurEnabled;
    readonly W.Threading.DispatcherTimer backdropTimer = new W.Threading.DispatcherTimer();
    readonly M.Brush opaqueTint = new M.SolidColorBrush(M.Color.FromRgb(32, 33, 37));
    M.Imaging.WriteableBitmap mist;
    readonly M.ImageBrush mistBrush = new M.ImageBrush { Stretch = M.Stretch.Fill };
    byte[] blurred;
    void InitLiveGlass()
    {
        InitLenses();
        reader = new BackdropReader(hwnd);
        Disposed += (s, e) =>
        {
            backdropTimer.Stop();
            reader.Dispose();
        };
        backdropTimer.Interval = TimeSpan.FromMilliseconds(75);
        backdropTimer.Tick += (s, e) =>
        {
            if (!panelDragging)
                RefreshBackdrop();
        };
    }
    void EnableLiveGlass()
    {
        glass.Background = opaqueTint;
    }
    void StartLiveGlass()
    {
        int session = showId;
        panel.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Render,
                                     new Action(() =>
                                                {
                                                    if (panel.IsVisible && session == showId)
                                                        RefreshBackdrop();
                                                }));
        backdropTimer.Start();
    }
    void StopLiveGlass()
    {
        EndPanelDrag();
        backdropTimer.Stop();
        StopLenses();
        blurEnabled = false;
        glass.Background = opaqueTint;
        mistBrush.ImageSource = null;
        mist = null;
        reader.Pause();
    }
    void RefreshBackdrop()
    {
        if (!panel.IsVisible)
            return;
        var origin = panel.PointToScreen(new W.Point(0, 0));
        int w = (int)Math.Round(panel.ActualWidth * dpi), h = (int)Math.Round(panel.ActualHeight * dpi);
        if (!reader.Read((int)Math.Round(origin.X), (int)Math.Round(origin.Y), w, h))
        {
            glass.Background = opaqueTint;
            StopLenses();
            blurEnabled = false;
            return;
        }
        // Average the background in small tiles, then interpolate across tile centres.
        int cols = Math.Max(2, w / 16), rowsCount = Math.Max(2, h / 16);
        if (mist == null || mist.PixelWidth != cols || mist.PixelHeight != rowsCount)
        {
            mist = new M.Imaging.WriteableBitmap(cols, rowsCount, 96, 96, M.PixelFormats.Bgr32, null);
            blurred = new byte[cols * rowsCount * 4];
            mistBrush.ImageSource = mist;
        }
        var pixels = reader.Pixels;
        for (int j = 0; j < rowsCount; j++)
            for (int i = 0; i < cols; i++)
            {
                int r = 0, g = 0, b = 0, count = 0;
                for (int y = j * h / rowsCount; y < (j + 1) * h / rowsCount; y += 2)
                    for (int x = i * w / cols; x < (i + 1) * w / cols; x += 2)
                    {
                        int k = y * reader.Stride + x * 4;
                        b += pixels[k];
                        g += pixels[k + 1];
                        r += pixels[k + 2];
                        count++;
                    }
                int at = (j * cols + i) * 4;
                blurred[at] = (byte)(b / count);
                blurred[at + 1] = (byte)(g / count);
                blurred[at + 2] = (byte)(r / count);
            }
        mist.WritePixels(new W.Int32Rect(0, 0, cols, rowsCount), blurred, cols * 4, 0);
        glass.Background = mistBrush;
        blurEnabled = true;
        if (lenses)
            PaintLenses();
    }
}

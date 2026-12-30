using System;
using W = System.Windows;
using M = System.Windows.Media;

partial class Shade
{
    BackdropReader reader;
    bool blurEnabled;
    readonly W.Threading.DispatcherTimer backdropTimer = new W.Threading.DispatcherTimer();
    readonly M.Brush opaqueTint = new M.SolidColorBrush(M.Color.FromRgb(32, 33, 37));
    readonly M.Brush lightOpaqueTint = new M.SolidColorBrush(M.Color.FromRgb(232, 236, 243));
    M.Imaging.WriteableBitmap mist;
    readonly M.ImageBrush mistBrush = new M.ImageBrush { Stretch = M.Stretch.Fill };
    byte[] blurred;
    // Lift the blurred backdrop slightly before the dark cover. These are
    // deliberately modest so the centre still reads as dark smoke glass.
    const double BackdropSaturation = 1.15;
    const double BackdropGain = 1.05;
    void EnhanceBackdrop(double r, double g, double b,
                         out byte outR, out byte outG, out byte outB)
    {
        double luma = .299 * r + .587 * g + .114 * b;
        double gain = BackdropGain * backdropCompensation;
        double nr = (luma + (r - luma) * BackdropSaturation) * gain;
        double ng = (luma + (g - luma) * BackdropSaturation) * gain;
        double nb = (luma + (b - luma) * BackdropSaturation) * gain;
        outR = (byte)Math.Max(0, Math.Min(255, Math.Round(nr)));
        outG = (byte)Math.Max(0, Math.Min(255, Math.Round(ng)));
        outB = (byte)Math.Max(0, Math.Min(255, Math.Round(nb)));
    }
    // The captured buffer is the glass body plus a small margin so the corner
    // refraction can sample real pixels just outside the body's edge. Mist
    // tiles still cover only the body rectangle.
    int backdropW, backdropH, backdropMargin;
    // A quarter-resolution average of the same captured frame is used only by
    // the refraction rim: it keeps the edge clearer than the frosted centre
    // without pasting razor-sharp text fragments into the bevel.
    byte[] rimBlur;
    int rimBlurW, rimBlurH, rimBlurStride;
    System.Windows.Controls.Border ambientGlow;
    double ambientShown;
    readonly System.Collections.Generic.List<double> visibleLumas =
        new System.Collections.Generic.List<double>();
    void InitLiveGlass()
    {
        InitLenses();
        InitShadowLayer();
        ambientGlow = panel.FindName("AmbientGlow") as System.Windows.Controls.Border;
        // Fixed top-left viewport: the blurred backdrop must not stretch as
        // the glass grows. It is captured at maximum panel height once and the
        // glass simply reveals more of the same screen-anchored image.
        mistBrush.ViewportUnits = M.BrushMappingMode.Absolute;
        mistBrush.AlignmentX = M.AlignmentX.Left;
        mistBrush.AlignmentY = M.AlignmentY.Top;
        mistBrush.TileMode = M.TileMode.None;
        // One source of truth for the cover colour, shared with CornerLens.
        var cover = panel.FindName("Cover") as System.Windows.Controls.Border;
        if (cover != null)
            cover.Background = new M.SolidColorBrush(
                M.Color.FromArgb((byte)coverAlpha, (byte)coverR, (byte)coverG, (byte)coverB));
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
        themeKnown = false;
        ambientShown = 0;
        if (ambientGlow != null)
            ambientGlow.Opacity = 0;
        glass.Background = lightAppearance ? lightOpaqueTint : opaqueTint;
    }
    void StartLiveGlass()
    {
        int session = showId;
        panel.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Render,
                                     new Action(() =>
                                                {
                if (panelWanted && session == showId)
                    RefreshBackdrop();
                                                }));
        backdropTimer.Start();
    }
    void StopLiveGlass()
    {
        CancelShapeAnimation();
        EndPanelDrag();
        backdropTimer.Stop();
        StopLenses();
        blurEnabled = false;
        ambientShown = 0;
        if (ambientGlow != null)
            ambientGlow.Opacity = 0;
        glass.Background = lightAppearance ? lightOpaqueTint : opaqueTint;
        mistBrush.ImageSource = null;
        mist = null;
        reader.Pause();
    }
    void RefreshBackdrop()
    {
        if (!panelWanted)
            return;
        // Capture the glass body only. The transparent shadow margin must not
        // be compressed into the body or mixed into the blurred backdrop.
        var origin = BodyOriginPx();
        int w = BodyWidthPx(), h = BodyHeightPx();
        if (w < 1 || h < 1)
            return;
        int margin = Math.Max(2, (int)Math.Ceiling(8 * scale));
        // Capture the full possible expansion height from the fixed top-left,
        // so growing the glass reveals real pixels instead of stretching the
        // previous blurred image.
        int captureH = Math.Max(h, (int)Math.Ceiling(NominalBodyHeight * scale));
        if (!reader.Read(origin.X - margin, origin.Y - margin, w + 2 * margin,
                         captureH + 2 * margin, panelDragging))
        {
            glass.Background = lightAppearance ? lightOpaqueTint : opaqueTint;
            StopLenses();
            blurEnabled = false;
            rimBlur = null;
            ambientShown = 0;
            if (ambientGlow != null)
                ambientGlow.Opacity = 0;
            UpdateShadowLayer();
            return;
        }
        backdropW = w;
        backdropH = h;
        backdropMargin = margin;
        // Average the background in small tiles, then interpolate across tile centres.
        int cols = Math.Max(2, w / 16), rowsCount = Math.Max(2, captureH / 16);
        if (mist == null || mist.PixelWidth != cols || mist.PixelHeight != rowsCount)
        {
            mist = new M.Imaging.WriteableBitmap(cols, rowsCount, 96, 96, M.PixelFormats.Bgr32, null);
            blurred = new byte[cols * rowsCount * 4];
            mistBrush.ImageSource = mist;
        }
        var pixels = reader.Pixels;
        visibleLumas.Clear();
        for (int j = 0; j < rowsCount; j++)
            for (int i = 0; i < cols; i++)
            {
                int r = 0, g = 0, b = 0, count = 0;
                for (int y = j * captureH / rowsCount; y < (j + 1) * captureH / rowsCount; y += 2)
                    for (int x = i * w / cols; x < (i + 1) * w / cols; x += 2)
                    {
                    int k = (y + margin) * reader.Stride + (x + margin) * 4;
                        b += pixels[k];
                        g += pixels[k + 1];
                        r += pixels[k + 2];
                        count++;
                    }
      byte vr, vg, vb;
      EnhanceBackdrop(r / (double)count, g / (double)count, b / (double)count, out vr, out vg, out vb);
      int at = (j * cols + i) * 4;
      blurred[at] = vb;
      blurred[at + 1] = vg;
      blurred[at + 2] = vr;
      if (j * captureH / rowsCount < h)
          visibleLumas.Add(.299 * vr + .587 * vg + .114 * vb);
            }
        mistBrush.Viewport = new W.Rect(0, 0, w / scale, captureH / scale);
        if (visibleLumas.Count > 0)
        {
            // Use the median, not the mean: when only part of the panel is
            // over a bright/colourful window, a minority of bright tiles must
            // not flip the whole glass to the light theme.
            visibleLumas.Sort();
            int count = visibleLumas.Count;
            double medianLuma = count % 2 == 1
                ? visibleLumas[count / 2]
                : .5 * (visibleLumas[count / 2 - 1] + visibleLumas[count / 2]);
            // Do not switch the whole-panel appearance mid-drag or mid-morph.
            // Wait until the panel is still again, so crossing a coloured
            // window with the pointer does not strobe the glass.
            if (!themeKnown || (!panelDragging && !shapeAnimating))
                UpdateThemeFromMedian(medianLuma);
            if (ambientGlow != null)
            {
            // Very faint cool bounce only over darker desktops; white or
            // bright coloured backgrounds get none, so the outer edge cannot
            // turn into a neon halo.
            double darkFactor = 1 - Smooth(35, 115, medianLuma);
            double target = .065 * darkFactor;
            ambientShown += (target - ambientShown) * .35;
            if (Math.Abs(target - ambientShown) < .0005)
                ambientShown = target;
            ambientGlow.Opacity = ambientShown;
            }
        }
        UpdateShadowLayer();
        mist.WritePixels(new W.Int32Rect(0, 0, cols, rowsCount), blurred, cols * 4, 0);
        int rgbW = reader.Width, rgbH = reader.Height;
        int softW = (rgbW + 3) / 4, softH = (rgbH + 3) / 4;
        if (rimBlur == null || rimBlurW != softW || rimBlurH != softH)
        {
            rimBlurW = softW;
            rimBlurH = softH;
            rimBlurStride = softW * 4;
            rimBlur = new byte[softW * softH * 4];
        }
        for (int sy = 0; sy < softH; sy++)
            for (int sx = 0; sx < softW; sx++)
            {
                int r = 0, g = 0, b = 0, count = 0;
                int x0 = sx * 4, x1 = Math.Min(rgbW, x0 + 4);
                int y0 = sy * 4, y1 = Math.Min(rgbH, y0 + 4);
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int k = y * reader.Stride + x * 4;
                        b += pixels[k];
                        g += pixels[k + 1];
                        r += pixels[k + 2];
                        count++;
                    }
                byte vr, vg, vb;
                EnhanceBackdrop(r / (double)count, g / (double)count, b / (double)count,
                                out vr, out vg, out vb);
                int at = (sy * softW + sx) * 4;
                rimBlur[at] = vb;
                rimBlur[at + 1] = vg;
                rimBlur[at + 2] = vr;
            }
        glass.Background = mistBrush;
        blurEnabled = true;
        if (lenses)
            PaintLenses();
    }
}

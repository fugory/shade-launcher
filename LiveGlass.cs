using System;
using C = System.Windows.Controls;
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
    // One continuous transfer curve for both the frosted centre and the rim.
    // The glass keeps more colour than a neutral overlay in the midtones.
    static void EnhanceBackdrop(double r, double g, double b,
                                out byte outR, out byte outG, out byte outB)
    {
        double luma = .299 * r + .587 * g + .114 * b;
        double light = Smooth(38, 215, luma);
        double transmission = .64 + .60 * light * (1 - light);
        double tint = 15 + 95 * light + (.54 - transmission) * luma;
        outR = (byte)Math.Min(255, r * transmission + tint + .5);
        outG = (byte)Math.Min(255, g * transmission + tint + 2.5);
        outB = (byte)Math.Min(255, b * transmission + tint + 6.5);
    }
    // Ink is chosen per control. Reuse frozen brushes so a moving backdrop never
    // has to recreate the result cards or interrupt a pending mouse click.
    static readonly M.SolidColorBrush[,] inks = new M.SolidColorBrush[2, 256];
    static M.SolidColorBrush Ink(bool light, byte alpha)
    {
        int i = light ? 1 : 0;
        return inks[i, alpha] ?? (inks[i, alpha] = light ? Solid(alpha, 18, 22, 30)
                                                        : Solid(alpha, 255, 255, 255));
    }
    double tileWidth, tileHeight;
    double TileLight(int k)
    {
        return .299 * blurred[k+2] + .587 * blurred[k+1] + .114 * blurred[k];
    }
    bool LightAt(double x, double y, double width, bool previous)
    {
        if (!blurEnabled) return lightAppearance;
        int cols = mist.PixelWidth, rowsCount = mist.PixelHeight;
        int left = Math.Max(0, (int)(x / tileWidth));
        int right = Math.Min(cols - 1, (int)((x + width) / tileWidth));
        double total = 0;
        int count = 0;
        for (int j = Math.Max(0, (int)((y-9) / tileHeight)); j <= Math.Min(rowsCount-1, (int)((y+9) / tileHeight)); j++)
            for (int i = left; i <= right; i++)
            {
                total += TileLight((j * cols + i) * 4);
                count++;
            }
        return count == 0 ? previous : total / count > (previous ? 118 : 137);
    }

    // Change ink at a local contrast boundary, without painting a plate behind
    // the text. Absolute offsets keep the transition anchored to the glass.
    M.Brush LineInk(double x, double y, double width, bool light, byte alpha, double scroll = 0)
    {
        if (!blurEnabled) return Ink(lightAppearance, alpha);
        int columns = mist.PixelWidth;
        int first = Math.Max(0, (int)(x / tileWidth));
        int last = Math.Min(columns-1, (int)((x+width) / tileWidth));
        int row = Math.Max(0, Math.Min(mist.PixelHeight-1, (int)(y / tileHeight)));
        M.LinearGradientBrush gradient = null;
        double previous = 0;
        bool current = light;
        for (int i = first; i <= last; i++)
        {
            double l = TileLight((row*columns+i)*4);
            bool next = l > 144 || (l >= 111 && light);
            if (i == first) current = next;
            if (next != current && width > 0)
            {
                if (gradient == null)
                {
                    gradient = new M.LinearGradientBrush { MappingMode = M.BrushMappingMode.Absolute,
                        StartPoint = new W.Point(scroll, 0), EndPoint = new W.Point(scroll + width, 0) };
                }
                double f = Math.Max(0, Math.Min(1, (128 - previous) / (l - previous)));
                double at = (i - .5 + f)*tileWidth - x;
                gradient.GradientStops.Add(new M.GradientStop(Ink(current, alpha).Color, (at-1)/width));
                gradient.GradientStops.Add(new M.GradientStop(Ink(next, alpha).Color, (at+1)/width));
                current = next;
            }
            previous = l;
        }
        if (gradient == null) return Ink(current, alpha);
        gradient.Freeze();
        return gradient;
    }
    string measuredLine;
    double measuredWidth;
    bool iconLight, escLight, noticeLight, handleLight;
    void UpdateLocalInk()
    {
        var hint = (C.TextBlock)panel.FindName("Hint");
        string line = box.Text.Length == 0 ? hint.Text : box.Text;
        if (line != measuredLine)
        {
            measuredLine = line;
            measuredWidth = line.Length > 160 ? surface.Width :
                new M.FormattedText(line, System.Globalization.CultureInfo.CurrentCulture,
                    W.FlowDirection.LeftToRight, new M.Typeface(box.FontFamily, box.FontStyle,
                    box.FontWeight, box.FontStretch), box.FontSize, M.Brushes.White, dpi).WidthIncludingTrailingWhitespace;
        }
        double width = Math.Min(measuredWidth + 6, box.ActualWidth > 1 ? box.ActualWidth : surface.Width - 172);
        double y = HeaderHeight / 2 + 4;
        lightAppearance = LightAt(76, y, width, lightAppearance);
        iconLight = LightAt(27, y, 32, iconLight);
        escLight = LightAt(surface.Width-63, y, 40, escLight);
        handleLight = LightAt(surface.Width/2-22, 11, 44, handleLight);
        var textInk = LineInk(76, y, width, lightAppearance, 255, box.HorizontalOffset);
        bool caretLight = LightAt(76, y, 2, lightAppearance);
        if (box.Text.Length > 0 && box.IsArrangeValid && textInk is M.LinearGradientBrush)
        {
            var caret = box.GetRectFromCharacterIndex(box.CaretIndex);
            if (!caret.IsEmpty) caretLight = LightAt(76 + caret.X, y, 2, lightAppearance);
        }
        box.CaretBrush = Ink(caretLight, 255);
        box.Foreground = textInk;
        if (hint.IsVisible)
            hint.Foreground = LineInk(78, y, width, lightAppearance, 196);
        ((System.Windows.Shapes.Path)panel.FindName("Magnifier")).Stroke = Ink(iconLight, 212);
        ((C.Border)panel.FindName("DragHandle")).Background = Ink(handleLight, 65);
        var esc = (C.Border)panel.FindName("Escape");
        esc.Background = Ink(escLight, 20);
        esc.BorderBrush = Ink(escLight, 30);
        ((C.TextBlock)panel.FindName("EscapeText")).Foreground = Ink(escLight, 221);
        var notice = (C.TextBlock)panel.FindName("SelectionNotice");
        if (notice.IsVisible && notice.ActualWidth > 0)
        {
            double x = surface.Width - 100 - notice.ActualWidth;
            noticeLight = LightAt(x, y, notice.ActualWidth, noticeLight);
            notice.Foreground = LineInk(x, y, notice.ActualWidth, noticeLight, 255);
        }
        foreach (W.FrameworkElement child in rows.Children)
        {
            if (!child.IsVisible || child.ActualWidth <= 0) continue;
            var card = child as ResultCard;
            var title = card == null ? child as C.TextBlock : card.Title;
            if (title == null || title.ActualWidth <= 0) continue;
            var pt = title.TranslatePoint(new W.Point(0, title.ActualHeight / 2), surface);
            bool light = LightAt(pt.X, pt.Y, title.ActualWidth, card == null ? title.Foreground == Ink(true, 255) : card.Light);
            title.Foreground = LineInk(pt.X, pt.Y, title.ActualWidth, light, 255);
            if (card != null)
            {
                card.Light = light;
                card.BorderBrush = Ink(light, (byte)(card.Selected ? 55 : 0));
                card.Background = Ink(light, (byte)(card.Selected ? 25 : card.IsMouseOver ? 14 : 0));
            }
        }
    }
    // The captured buffer is the glass body plus a small margin so the corner
    // refraction can sample real pixels just outside the body's edge. Mist
    // tiles still cover only the body rectangle.
    int backdropW, backdropH, backdropMargin;
    // Filter the same 4 px samples for both paths. A compact kernel at the rim
    // keeps refraction legible; the centre mixes a tighter Gaussian with a soft
    // tail. Weights include the fractional phase of each output pixel centre.
    sealed class MistAxis
    {
        const int Taps = 14;
        int span, inset, source, output, step;
        int[] indices, weights;
        public void Prepare(int pixels, int margin, int inputCount, int count, int stride)
        {
            if (span == pixels && inset == margin && source == inputCount && output == count && step == stride)
                return;
            span = pixels;
            inset = margin;
            source = inputCount;
            output = count;
            step = stride;
            indices = new int[count * Taps];
            weights = new int[count * Taps];
            var kernel = new double[Taps];
            for (int i = 0; i < count; i++)
            {
                double centre = (margin + (i + .5) * pixels / count) / 4 - .5;
                int first = (int)Math.Floor(centre) - Taps / 2 + 1;
                double total = 0;
                for (int t = 0; t < Taps; t++)
                {
                    double d = first + t - centre;
                    kernel[t] = Math.Exp(-d * d / 10) + .22 * Math.Exp(-d * d / 28);
                    total += kernel[t];
                    indices[i * Taps + t] = Math.Max(0, Math.Min(inputCount - 1, first + t)) * stride;
                }
                // Round cumulative weights so a flat colour stays exactly flat.
                double sum = 0;
                int previous = 0;
                for (int t = 0; t < Taps; t++)
                {
                    sum += kernel[t];
                    int next = (int)Math.Round(256 * sum / total);
                    weights[i * Taps + t] = next - previous;
                    previous = next;
                }
            }
        }
        public void Filter(byte[] input, byte[] dest, int lines, int inputLine, int destLine, int destStep)
        {
            for (int line = 0; line < lines; line++)
            {
                int start = line * inputLine, dst = line * destLine;
                for (int i = 0; i < output; i++, dst += destStep)
                {
                    int b = 128, g = 128, r = 128;
                    for (int k = i * Taps; k < (i + 1) * Taps; k++)
                    {
                        int src = start + indices[k], weight = weights[k];
                        b += input[src] * weight;
                        g += input[src + 1] * weight;
                        r += input[src + 2] * weight;
                    }
                    dest[dst] = (byte)(b >> 8);
                    dest[dst + 1] = (byte)(g >> 8);
                    dest[dst + 2] = (byte)(r >> 8);
                }
            }
        }
    }
    readonly MistAxis mistX = new MistAxis(), mistY = new MistAxis();
    byte[] filterScratch;
    void FilterGlass(int w, int captureH, int margin, int cols, int rowsCount)
    {
        if (filterScratch == null || filterScratch.Length != rimBlur.Length)
            filterScratch = new byte[rimBlur.Length];
        mistX.Prepare(w, margin, rimBlurW, cols, 4);
        mistY.Prepare(captureH, margin, rimBlurH, rowsCount, cols * 4);
        mistX.Filter(rimBlur, filterScratch, rimBlurH, rimBlurStride, cols * 4, 4);
        mistY.Filter(filterScratch, blurred, cols, 4, 4, cols * 4);
        if (!lenses) return;
        // Balanced 3x3 tent. Keep the outer sample ring for edge clamping.
        for (int y = 0; y < rimBlurH; y++)
        {
            int start = y * rimBlurStride, end = start + rimBlurStride - 4;
            for (int i = start; i <= end; i += 4)
            {
                int left = Math.Max(start, i - 4), right = Math.Min(end, i + 4);
                for (int c = 0; c < 3; c++)
                    filterScratch[i+c] = (byte)((rimBlur[left+c] + 2 * rimBlur[i+c] + rimBlur[right+c] + 2) >> 2);
            }
        }
        for (int i = rimBlurStride; i < rimBlur.Length - rimBlurStride; i++)
            rimBlur[i] = (byte)((filterScratch[i-rimBlurStride] + 2 * filterScratch[i] +
                                 filterScratch[i+rimBlurStride] + 2) >> 2);
    }
    byte[] rimBlur;
    int rimBlurW, rimBlurH, rimBlurStride;
    System.Windows.Controls.Border ambientGlow;
    double ambientShown;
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
    bool awaitingBackdrop;
    void EnableLiveGlass()
    {
        // Keep the HWND focusable. Only expose pixels prepared for this opening.
        awaitingBackdrop = true;
        panel.Opacity = 0;
        lightAppearance = iconLight = escLight = noticeLight = handleLight = false;
        ambientShown = 0;
        if (ambientGlow != null)
            ambientGlow.Opacity = 0;
        glass.Background = opaqueTint;
    }
    void StartLiveGlass()
    {
        int session = showId;
        panel.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Render, new Action(() =>
        {
            if (!panelWanted || session != showId) return;
            RefreshBackdrop();
            if (!panelWanted || session != showId) return;
            // A failed capture must still leave a usable neutral search box.
            if (!blurEnabled) UpdateLocalInk();
            awaitingBackdrop = false;
            panel.Opacity = 1;
        }));
        backdropTimer.Start();
    }
    void StopLiveGlass()
    {
        CancelShapeAnimation();
        EndPanelDrag();
        backdropTimer.Stop();
        awaitingBackdrop = false;
        StopLenses();
        rimBlur = null;
        blurEnabled = false;
        measuredLine = null;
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
            UpdateLocalInk();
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
        // Store the body at 1/8 resolution. The viewport still spans the exact pixel extent.
        int cols = Math.Max(2, w / 8), rowsCount = Math.Max(2, captureH / 8);
        if (mist == null || mist.PixelWidth != cols || mist.PixelHeight != rowsCount)
        {
            mist = new M.Imaging.WriteableBitmap(cols, rowsCount, 96, 96, M.PixelFormats.Bgr32, null);
            blurred = new byte[cols * rowsCount * 4];
            mistBrush.ImageSource = mist;
        }
        var pixels = reader.Pixels;
        int rgbW = reader.Width, rgbH = reader.Height;
        int softW = (rgbW + 3) / 4, softH = (rgbH + 3) / 4;
        if (rimBlur == null || rimBlurW != softW || rimBlurH != softH)
        {
            rimBlurW = softW;
            rimBlurH = softH;
            rimBlurStride = softW * 4;
            rimBlur = new byte[softW * softH * 4];
        }
        int stride = reader.Stride;
        for (int sy = 0; sy < softH; sy++)
            for (int sx = 0; sx < softW; sx++)
            {
                int r = 0, g = 0, b = 0;
                int width = Math.Min(4, rgbW - sx * 4);
                int height = Math.Min(4, rgbH - sy * 4);
                int first = sy * 4 * stride + sx * 16;
                for (int y = 0; y < height; y++)
                {
                    int k = first + y * stride;
                    if (width == 4)
                    {
                        b += pixels[k] + pixels[k+4] + pixels[k+8] + pixels[k+12];
                        g += pixels[k+1] + pixels[k+5] + pixels[k+9] + pixels[k+13];
                        r += pixels[k+2] + pixels[k+6] + pixels[k+10] + pixels[k+14];
                    }
                    else
                        for (int x = 0; x < width; x++, k += 4)
                        {
                            b += pixels[k];
                            g += pixels[k+1];
                            r += pixels[k+2];
                        }
                }
                double weight = 1.0 / (width * height);
                byte vr, vg, vb;
                EnhanceBackdrop(r * weight, g * weight, b * weight, out vr, out vg, out vb);
                int at = (sy * softW + sx) * 4;
                rimBlur[at] = vb;
                rimBlur[at + 1] = vg;
                rimBlur[at + 2] = vr;
            }
        FilterGlass(w, captureH, margin, cols, rowsCount);
        double glow = 0;
        int visible = 0;
        for (int j = 0; j < rowsCount && j * captureH / rowsCount < h; j++)
            for (int i = 0; i < cols; i++)
            {
                glow += 1 - Smooth(35, 115, TileLight((j * cols + i) * 4));
                visible++;
            }
        mistBrush.Viewport = new W.Rect(0, 0, w / scale, captureH / scale);
        tileWidth = w / scale / cols;
        tileHeight = captureH / scale / rowsCount;
        blurEnabled = true;
        UpdateLocalInk();
        if (ambientGlow != null && visible > 0)
        {
            double target = .065 * glow / visible;
            ambientShown += (target - ambientShown) * .35;
            ambientGlow.Opacity = ambientShown;
        }
        UpdateShadowLayer();
        mist.WritePixels(new W.Int32Rect(0, 0, cols, rowsCount), blurred, cols * 4, 0);
        glass.Background = mistBrush;
        if (lenses)
            PaintLenses();
    }
}

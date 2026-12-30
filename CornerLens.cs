using System;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using Forms = System.Windows.Forms;

partial class Shade
{
    // Full-perimeter convex rim prototype: centre stays flat, the perimeter
    // carries a rounded raised band. Only the incoming background is bent
    // here; the face light and shadows stay in their own layers.
    const double RimWidth = 18;       // DIP from the glass outline inward
    const double RimPeakDepth = 5;    // DIP, displacement peaks in the outer half
    const double RimStrength = 5.2;   // DIP of sample displacement at the peak
    // The sharp rim sample is composited with the same cover as the blurred
    // centre (#9416181E over the captured backdrop, about 58% alpha). The
    // cover is intentionally lighter than v28: vibrancy is lifted in
    // LiveGlass before this cover, so both centre and rim stay in sync.
    int coverAlpha = 0x94;
    int coverR = 0x16, coverG = 0x18, coverB = 0x1E;

    readonly C.Image[] corners = new C.Image[4]; // top, bottom, left, right bands
    Forms.ToolStripMenuItem lensOption;
    bool lenses = true;
    Forms.ToolStripMenuItem LensOption()
    {
        lensOption = new Forms.ToolStripMenuItem("圆角轻折射    F6") { Checked = lenses };
        lensOption.Click += (s, e) => ToggleLenses();
        return lensOption;
    }
    void ToggleLenses()
    {
        lenses = !lenses;
        if (lensOption != null)
            lensOption.Checked = lenses;
        if (lenses && panelWanted)
            StartLenses();
        else
            StopLenses();
    }
    void InitLenses()
    {
        var canvas = (C.Canvas)panel.FindName("Lenses");
        for (int i = 0; i < 4; i++)
        {
            corners[i] = new C.Image { Stretch = M.Stretch.Fill, IsHitTestVisible = false };
            canvas.Children.Add(corners[i]);
        }
        panel.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.F6 && !e.IsRepeat)
            {
                ToggleLenses();
                e.Handled = true;
            }
        };
        InitRimLight();
    }
    void StartLenses()
    {
        if (!lenses || !blurEnabled || !panelWanted)
            return;
        PaintLenses();
    }
    void StopLenses()
    {
        foreach (var image in corners)
            if (image != null)
                image.Source = null;
    }
    struct Ray
    {
        public int source, destination, alpha;
        public double fx, fy;
    }
    struct Band
    {
        public int x, y, w, h;
    }
    readonly Band[] bands = new Band[4];
    readonly Ray[][] rays = new Ray[4][];
    readonly M.Imaging.WriteableBitmap[] images = new M.Imaging.WriteableBitmap[4];
    readonly byte[][] bandPixels = new byte[4][];
    int mapWidth, mapHeight, mapRadius, mapStride, mapMargin;
    int mapBlurW, mapBlurH, mapBlurStride;
    double mapScale, mapCornerRadius;
    static double Smooth(double edge0, double edge1, double value)
    {
        double t = Math.Max(0, Math.Min(1, (value - edge0) / (edge1 - edge0)));
        return t * t * (3 - 2 * t);
    }
    void MapLensesLegacy(int w, int h, int rim)
    {
        mapWidth = w;
        mapHeight = h;
        mapRadius = rim;
        mapScale = scale;
        mapStride = reader.Stride;
        mapMargin = backdropMargin;
        mapBlurW = rimBlurW;
        mapBlurH = rimBlurH;
        mapBlurStride = rimBlurStride;
        mapCornerRadius = cornerRadiusDip;
        int softW = rimBlurW, softH = rimBlurH;
        int bufferW = reader.Width, bufferH = reader.Height;
        double radiusPx = Math.Min(cornerRadiusDip * scale, Math.Min(w, h) / 2.0);
        double ax = w / 2.0 - radiusPx, ay = h / 2.0 - radiusPx;
        // The horizontal bands must reach at least the corner radius so a
        // capsule end (radius = half height) is covered completely.
        int end = Math.Min(h / 2, Math.Max(rim, (int)Math.Ceiling(radiusPx)));
        int middle = Math.Max(0, h - end * 2);
        bands[0] = new Band { x = 0, y = 0, w = w, h = end };
        bands[1] = new Band { x = 0, y = h - end, w = w, h = end };
        bands[2] = new Band { x = 0, y = end, w = rim, h = middle };
        bands[3] = new Band { x = w - rim, y = end, w = rim, h = middle };
        for (int i = 0; i < 4; i++)
        {
            var band = bands[i];
            var map = new System.Collections.Generic.List<Ray>(band.w * Math.Max(1, band.h));
            if (band.w <= 0 || band.h <= 0)
            {
                rays[i] = new Ray[0];
                images[i] = null;
                bandPixels[i] = null;
                continue;
            }
            for (int ly = 0; ly < band.h; ly++)
                for (int lx = 0; lx < band.w; lx++)
                {
                    int x = band.x + lx, y = band.y + ly;
                    // Inward distance and outward unit normal of a rounded
                    // rectangle, evaluated at the pixel centre.
                    double dx = x + .5 - w / 2.0, dy = y + .5 - h / 2.0;
                    double qx = Math.Abs(dx) - ax, qy = Math.Abs(dy) - ay;
                    double nx = 0, ny = 0, inward;
                    if (qx <= 0 && qy <= 0)
                    {
                        double west = w / 2.0 - Math.Abs(dx);
                        double north = h / 2.0 - Math.Abs(dy);
                        if (west < north)
                        {
                            inward = west;
                            nx = dx >= 0 ? 1 : -1;
                        }
                        else
                        {
                            inward = north;
                            ny = dy >= 0 ? 1 : -1;
                        }
                    }
                    else if (qx > 0 && qy <= 0)
                    {
                        inward = w / 2.0 - Math.Abs(dx);
                        nx = dx >= 0 ? 1 : -1;
                    }
                    else if (qx <= 0 && qy > 0)
                    {
                        inward = h / 2.0 - Math.Abs(dy);
                        ny = dy >= 0 ? 1 : -1;
                    }
                    else
                    {
                        double cx = dx >= 0 ? ax : -ax, cy = dy >= 0 ? ay : -ay;
                        double vx = dx - cx, vy = dy - cy;
                        double length = Math.Sqrt(vx * vx + vy * vy);
                        if (length < .0001)
                        {
                            inward = radiusPx;
                            ny = -1;
                        }
                        else
                        {
                            inward = radiusPx - length;
                            nx = vx / length;
                            ny = vy / length;
                        }
                    }
                    if (inward <= .2)
                        continue;
                    double depth = inward / scale; // DIP from the outline
                    if (depth >= RimWidth)
                        continue;
                    // Raised-rim height profile: zero at the outline and at the
                    // flat centre, with a smooth crest biased toward the edge.
                    double profile = depth < RimPeakDepth
                        ? Smooth(0, RimPeakDepth, depth)
                        : 1 - Smooth(RimPeakDepth, RimWidth, depth);
                    double displacement = RimStrength * scale * profile;
                    // Clear rim sample fades in after the antialiased outline
                    // and back into the frosted centre without a seam.
                    double weight = .90 * Smooth(.3, 1.8, depth) *
                                    (1 - Smooth(RimWidth * .52, RimWidth, depth));
                    int alpha = (int)Math.Round(255 * weight);
                    if (alpha <= 0)
                        continue;
                    double px = Math.Max(1.5, Math.Min(bufferW - 1.001,
                        backdropMargin + x + nx * displacement));
                    double py = Math.Max(1.5, Math.Min(bufferH - 1.001,
                        backdropMargin + y + ny * displacement));
                    // Quarter-resolution soft buffer: pixel i covers the
                    // average of full pixels [4i, 4i+4), centred at 4i+1.5.
                    px = Math.Max(0, Math.Min(softW - 1.001, (px - 1.5) / 4.0));
                    py = Math.Max(0, Math.Min(softH - 1.001, (py - 1.5) / 4.0));
                    int ix = (int)px, iy = (int)py;
                    map.Add(new Ray
                    {
                        source = iy * mapBlurStride + ix * 4,
                        destination = (ly * band.w + lx) * 4,
                        fx = px - ix,
                        fy = py - iy,
                        alpha = alpha
                    });
                }
            rays[i] = map.ToArray();
            images[i] = new M.Imaging.WriteableBitmap(band.w, band.h, 96, 96, M.PixelFormats.Pbgra32, null);
            bandPixels[i] = new byte[band.w * band.h * 4];
        }
        // Map the physical-pixel bitmaps back onto the DIP Surface canvas.
        for (int i = 0; i < 4; i++)
        {
            var band = bands[i];
            var image = corners[i];
            if (band.w <= 0 || band.h <= 0)
            {
                image.Width = 0;
                image.Height = 0;
                image.Source = null;
                continue;
            }
            image.Width = band.w / scale;
            image.Height = band.h / scale;
            C.Canvas.SetLeft(image, band.x / scale);
            C.Canvas.SetTop(image, band.y / scale);
        }
    }
    void PaintLensesLegacy()
    {
        if (reader.Pixels == null || !blurEnabled)
            return;
        if (rimBlur == null)
            return;
        int w = backdropW, h = backdropH;
        int rim = Math.Min(Math.Min(w, h) / 2 - 1, (int)Math.Round(RimWidth * scale));
        if (rim < 2)
            return;
        if (mapWidth != w || mapHeight != h || mapRadius != rim || mapScale != scale ||
            mapStride != reader.Stride || mapMargin != backdropMargin ||
            mapBlurW != rimBlurW || mapBlurH != rimBlurH || mapBlurStride != rimBlurStride ||
            mapCornerRadius != cornerRadiusDip)
            MapLensesLegacy(w, h, rim);
        var p = rimBlur;
        int keep = 255 - coverAlpha;
        int[] cover = { coverB, coverG, coverR };
        for (int i = 0; i < 4; i++)
        {
            var band = bands[i];
            if (band.w <= 0 || band.h <= 0 || images[i] == null)
                continue;
            var output = bandPixels[i];
            Array.Clear(output, 0, output.Length);
            foreach (var ray in rays[i])
            {
                for (int c = 0; c < 3; c++)
                {
                    int k = ray.source + c;
                    double top = p[k] + ray.fx * (p[k + 4] - p[k]);
                    k += mapBlurStride;
                    double low = p[k] + ray.fx * (p[k + 4] - p[k]);
                    double sample = top + ray.fy * (low - top);
                    double tinted = (sample * keep + cover[c] * coverAlpha + 127.5) / 255.0;
                    output[ray.destination + c] = (byte)(tinted * ray.alpha / 255.0);
                }
                output[ray.destination + 3] = (byte)ray.alpha;
            }
            images[i].WritePixels(new W.Int32Rect(0, 0, band.w, band.h), output, band.w * 4, 0);
            corners[i].Source = images[i];
        }
    }

    // ---- Height-tracking lens cache ---------------------------------------
    // Top/bottom caps and the straight side bands are cached separately:
    // cap geometry is height-invariant, so only the straight sides are
    // regenerated when the panel grows. Source coordinates are stored relative
    // to each band origin and resolved against the current height in
    // PaintLenses, which lets F6 refraction follow every morph frame.
    struct Ray2
    {
        public int destination, alpha;
        public double rx, ry;
    }
    readonly Ray2[][] lensRays = new Ray2[4][];
    readonly Band[] lensBands = new Band[4];
    readonly M.Imaging.WriteableBitmap[] lensImages = new M.Imaging.WriteableBitmap[4];
    readonly byte[][] lensPixels = new byte[4][];
    int lensW, lensRim, lensEnd, lensMargin, lensBlurW, lensBlurH, lensBlurStride;
    double lensScale, lensCornerRadius;
    int lensSideW, lensSideRim, lensSideEnd, lensSideMiddle, lensSideMargin;
    int lensSideBlurW, lensSideBlurH, lensSideBlurStride;
    double lensSideScale, lensSideCornerRadius;
    void BuildLensRays(int index, int w, int geomH, double radiusPx,
                       int bandX, int bandY, int bandW, int bandH, int margin)
    {
        if (bandW <= 0 || bandH <= 0)
        {
            lensRays[index] = new Ray2[0];
            lensImages[index] = null;
            lensPixels[index] = null;
            lensBands[index] = new Band();
            return;
        }
        var map = new System.Collections.Generic.List<Ray2>(bandW * bandH);
        double ax = w / 2.0 - radiusPx, ay = geomH / 2.0 - radiusPx;
        for (int ly = 0; ly < bandH; ly++)
            for (int lx = 0; lx < bandW; lx++)
            {
                int x = bandX + lx, y = bandY + ly;
                double dx = x + .5 - w / 2.0, dy = y + .5 - geomH / 2.0;
                double qx = Math.Abs(dx) - ax, qy = Math.Abs(dy) - ay;
                double nx = 0, ny = 0, inward;
                if (qx <= 0 && qy <= 0)
                {
                    double west = w / 2.0 - Math.Abs(dx), north = geomH / 2.0 - Math.Abs(dy);
                    if (west < north)
                    {
                        inward = west;
                        nx = dx >= 0 ? 1 : -1;
                    }
                    else
                    {
                        inward = north;
                        ny = dy >= 0 ? 1 : -1;
                    }
                }
                else if (qx > 0 && qy <= 0)
                {
                    inward = w / 2.0 - Math.Abs(dx);
                    nx = dx >= 0 ? 1 : -1;
                }
                else if (qx <= 0 && qy > 0)
                {
                    inward = geomH / 2.0 - Math.Abs(dy);
                    ny = dy >= 0 ? 1 : -1;
                }
                else
                {
                    double cx = dx >= 0 ? ax : -ax, cy = dy >= 0 ? ay : -ay;
                    double vx = dx - cx, vy = dy - cy;
                    double length = Math.Sqrt(vx * vx + vy * vy);
                    if (length < .0001)
                    {
                        inward = radiusPx;
                        ny = -1;
                    }
                    else
                    {
                        inward = radiusPx - length;
                        nx = vx / length;
                        ny = vy / length;
                    }
                }
                if (inward <= .2)
                    continue;
                double depth = inward / scale;
                if (depth >= RimWidth)
                    continue;
                double profile = depth < RimPeakDepth
                    ? Smooth(0, RimPeakDepth, depth)
                    : 1 - Smooth(RimPeakDepth, RimWidth, depth);
                double displacement = RimStrength * scale * profile;
                double weight = .90 * Smooth(.3, 1.8, depth) *
                                (1 - Smooth(RimWidth * .52, RimWidth, depth));
                int alpha = (int)Math.Round(255 * weight);
                if (alpha <= 0)
                    continue;
                map.Add(new Ray2
                {
                    destination = (ly * bandW + lx) * 4,
                    alpha = alpha,
                    rx = margin + lx + nx * displacement,
                    ry = margin + ly + ny * displacement
                });
            }
        lensRays[index] = map.ToArray();
        lensBands[index] = new Band { x = bandX, y = bandY, w = bandW, h = bandH };
        lensImages[index] = new M.Imaging.WriteableBitmap(bandW, bandH, 96, 96,
                                                          M.PixelFormats.Pbgra32, null);
        lensPixels[index] = new byte[bandW * bandH * 4];
    }
    bool EnsureLensCaps(int w, int h, int end, int rim, double radiusPx)
    {
        if (lensW == w && lensEnd == end && lensRim == rim && lensScale == scale &&
            lensCornerRadius == cornerRadiusDip && lensMargin == backdropMargin &&
            lensBlurW == rimBlurW && lensBlurH == rimBlurH && lensBlurStride == rimBlurStride &&
            lensImages[0] != null && lensImages[1] != null)
            return false;
        lensW = w;
        lensEnd = end;
        lensRim = rim;
        lensScale = scale;
        lensCornerRadius = cornerRadiusDip;
        lensMargin = backdropMargin;
        lensBlurW = rimBlurW;
        lensBlurH = rimBlurH;
        lensBlurStride = rimBlurStride;
        BuildLensRays(0, w, h, radiusPx, 0, 0, w, end, backdropMargin);
        BuildLensRays(1, w, h, radiusPx, 0, h - end, w, end, backdropMargin);
        lensSideMiddle = -1;
        return true;
    }
    void EnsureLensSides(int w, int h, int end, int middle, int rim, double radiusPx)
    {
        if (lensSideW == w && lensSideRim == rim && lensSideEnd == end &&
            lensSideMiddle == middle && lensSideScale == scale &&
            lensSideCornerRadius == cornerRadiusDip && lensSideMargin == backdropMargin &&
            lensSideBlurW == rimBlurW && lensSideBlurH == rimBlurH &&
            lensSideBlurStride == rimBlurStride)
            return;
        lensSideW = w;
        lensSideRim = rim;
        lensSideEnd = end;
        lensSideMiddle = middle;
        lensSideScale = scale;
        lensSideCornerRadius = cornerRadiusDip;
        lensSideMargin = backdropMargin;
        lensSideBlurW = rimBlurW;
        lensSideBlurH = rimBlurH;
        lensSideBlurStride = rimBlurStride;
        if (middle <= 0)
        {
            lensRays[2] = new Ray2[0];
            lensRays[3] = new Ray2[0];
            lensImages[2] = null;
            lensImages[3] = null;
            lensPixels[2] = null;
            lensPixels[3] = null;
            lensBands[2] = new Band();
            lensBands[3] = new Band();
            return;
        }
        int sideH = Math.Max(h, end * 2 + rim * 8);
        BuildLensRays(2, w, sideH, radiusPx, 0, end, rim, middle, backdropMargin);
        BuildLensRays(3, w, sideH, radiusPx, w - rim, end, rim, middle, backdropMargin);
    }
    void LayoutLensCanvas(int w, int h, int end, int middle, int rim)
    {
        double wDip = w / scale, topDip = end / scale;
        double rimDip = rim / scale, midDip = middle / scale;
        C.Canvas.SetLeft(corners[0], 0);
        C.Canvas.SetTop(corners[0], 0);
        corners[0].Width = wDip;
        corners[0].Height = topDip;
        C.Canvas.SetLeft(corners[1], 0);
        C.Canvas.SetTop(corners[1], (h - end) / scale);
        corners[1].Width = wDip;
        corners[1].Height = topDip;
        C.Canvas.SetLeft(corners[2], 0);
        C.Canvas.SetTop(corners[2], topDip);
        corners[2].Width = rimDip;
        corners[2].Height = midDip;
        C.Canvas.SetLeft(corners[3], (w - rim) / scale);
        C.Canvas.SetTop(corners[3], topDip);
        corners[3].Width = rimDip;
        corners[3].Height = midDip;
        if (middle <= 0)
        {
            corners[2].Source = null;
            corners[3].Source = null;
        }
    }
    void UpdateLensLayoutForCurrentSize()
    {
        if (corners[0] == null)
            return;
        int w = BodyWidthPx(), h = BodyHeightPx();
        if (w < 2 || h < 2)
            return;
        int rim = Math.Min(Math.Min(w, h) / 2 - 1, (int)Math.Round(RimWidth * scale));
        if (rim < 2)
            return;
        double radius = Math.Min(cornerRadiusDip * scale, Math.Min(w, h) / 2.0);
        int end = Math.Min(h / 2, Math.Max(rim, (int)Math.Ceiling(radius)));
        int middle = Math.Max(0, h - end * 2);
        // A geometry change should never leave a newly allocated band blank;
        // only height changes may repaint the moving bands alone.
        if (blurEnabled && reader.Pixels != null && rimBlur != null)
        {
            PaintLensesFrom(1);
            return;
        }
        LayoutLensCanvas(w, h, end, middle, rim);
    }
    void PaintLenses()
    {
        PaintLensesFrom(0);
    }
    void PaintLensesFrom(int firstBand)
    {
        if (reader.Pixels == null || !blurEnabled || rimBlur == null)
            return;
        // Use the body as it is now. rimBlur now always contains the full
        // possible expansion height captured from the fixed top-left, so the
        // side strips and the moving bottom cap can be resampled for every
        // animation frame without stretching their previous bitmaps.
        int w = BodyWidthPx(), h = BodyHeightPx();
        if (w < 2 || h < 2)
            return;
        int rim = Math.Min(Math.Min(w, h) / 2 - 1, (int)Math.Round(RimWidth * scale));
        if (rim < 2)
            return;
        double radius = Math.Min(cornerRadiusDip * scale, Math.Min(w, h) / 2.0);
        int end = Math.Min(h / 2, Math.Max(rim, (int)Math.Ceiling(radius)));
        int middle = Math.Max(0, h - end * 2);
        bool capsRebuilt = EnsureLensCaps(w, h, end, rim, radius);
        EnsureLensSides(w, h, end, middle, rim, radius);
        LayoutLensCanvas(w, h, end, middle, rim);
        if (capsRebuilt)
            firstBand = 0;
        var p = rimBlur;
        int softW = rimBlurW, softH = rimBlurH, stride = rimBlurStride;
        int keep = 255 - coverAlpha;
        int[] cover = { coverB, coverG, coverR };
        for (int i = firstBand; i < 4; i++)
        {
            var band = lensBands[i];
            if (lensImages[i] == null || lensRays[i] == null || band.w <= 0 || band.h <= 0)
            {
                corners[i].Source = null;
                continue;
            }
            int bx = i == 3 ? w - rim : 0;
            int by = i == 0 ? 0 : i == 1 ? h - end : end;
            var output = lensPixels[i];
            Array.Clear(output, 0, output.Length);
            foreach (var ray in lensRays[i])
            {
                double sx = Math.Max(0, Math.Min(softW - 1.001, (bx + ray.rx - 1.5) / 4.0));
                double sy = Math.Max(0, Math.Min(softH - 1.001, (by + ray.ry - 1.5) / 4.0));
                int ix = (int)sx, iy = (int)sy;
                double fx = sx - ix, fy = sy - iy;
                for (int c = 0; c < 3; c++)
                {
                    int k = iy * stride + ix * 4 + c;
                    double top = p[k] + fx * (p[k + 4] - p[k]);
                    k += stride;
                    double low = p[k] + fx * (p[k + 4] - p[k]);
                    double sample = top + fy * (low - top);
                    double tinted = (sample * keep + cover[c] * coverAlpha + 127.5) / 255.0;
                    output[ray.destination + c] = (byte)(tinted * ray.alpha / 255.0);
                }
                output[ray.destination + 3] = (byte)ray.alpha;
            }
            lensImages[i].WritePixels(new W.Int32Rect(0, 0, band.w, band.h), output, band.w * 4, 0);
            corners[i].Source = lensImages[i];
        }
    }

    // ---- Geometry-driven rim lighting -------------------------------------
    // Same rounded-rectangle distance field and raised-rim profile as the
    // refraction bands. The surface height is a smooth bump over the rim; its
    // slope gives the horizontal normal, and a fixed upper-left front light
    // produces: a narrow outer specular on the upper-left curvature, soft
    // inner shade where the inner slope turns away from the light, and a much
    // fainter opposing reflection on the lower-right inner slope.
    const double RimLightHeight = 2.4; // DIP of surface height across the rim
    readonly C.Image[] rimLights = new C.Image[4];
    readonly M.Imaging.WriteableBitmap[] rimLightImages = new M.Imaging.WriteableBitmap[4];
    readonly byte[][] rimLightPixels = new byte[4][];
    int rimLightW, rimLightH, rimLightRim, rimLightEnd;
    double rimLightScale, rimLightCornerRadius;
    void InitRimLight()
    {
        var canvas = (C.Canvas)panel.FindName("RimLight");
        if (canvas == null)
            return;
        for (int i = 0; i < 4; i++)
        {
            rimLights[i] = new C.Image { Stretch = M.Stretch.Fill, IsHitTestVisible = false };
            canvas.Children.Add(rimLights[i]);
        }
    }
    static bool RimDepthNormal(int x, int y, int w, int h, double radius,
                               out double nx, out double ny, out double inward)
    {
        double dx = x + .5 - w / 2.0, dy = y + .5 - h / 2.0;
        double ax = w / 2.0 - radius, ay = h / 2.0 - radius;
        double qx = Math.Abs(dx) - ax, qy = Math.Abs(dy) - ay;
        nx = ny = 0;
        if (qx <= 0 && qy <= 0)
        {
            double west = w / 2.0 - Math.Abs(dx), north = h / 2.0 - Math.Abs(dy);
            if (west < north)
            {
                inward = west;
                nx = dx >= 0 ? 1 : -1;
            }
            else
            {
                inward = north;
                ny = dy >= 0 ? 1 : -1;
            }
        }
        else if (qx > 0 && qy <= 0)
        {
            inward = w / 2.0 - Math.Abs(dx);
            nx = dx >= 0 ? 1 : -1;
        }
        else if (qx <= 0 && qy > 0)
        {
            inward = h / 2.0 - Math.Abs(dy);
            ny = dy >= 0 ? 1 : -1;
        }
        else
        {
            double cx = dx >= 0 ? ax : -ax, cy = dy >= 0 ? ay : -ay;
            double vx = dx - cx, vy = dy - cy;
            double length = Math.Sqrt(vx * vx + vy * vy);
            if (length < .0001)
            {
                inward = radius;
                ny = -1;
            }
            else
            {
                inward = radius - length;
                nx = vx / length;
                ny = vy / length;
            }
        }
        return inward > 0;
    }
    void UpdateRimLight()
    {
        if (panel == null || scale <= 0 || rimLights[0] == null)
            return;
        int w = BodyWidthPx(), h = BodyHeightPx();
        if (w < 2 || h < 2)
            return;
        int rim = Math.Min(Math.Min(w, h) / 2 - 1, (int)Math.Round(RimWidth * scale));
        if (rim < 2)
            return;
        double radius = Math.Min(cornerRadiusDip * scale, Math.Min(w, h) / 2.0);
        int end = Math.Min(h / 2, Math.Max(rim, (int)Math.Ceiling(radius)));
        int middle = Math.Max(0, h - end * 2);
        bool rebuild = rimLightImages[0] == null || rimLightW != w || rimLightRim != rim ||
                       rimLightEnd != end || rimLightScale != scale ||
                       rimLightCornerRadius != cornerRadiusDip;
        if (rebuild)
        {
            rimLightW = w;
            rimLightH = h;
            rimLightRim = rim;
            rimLightEnd = end;
            rimLightScale = scale;
            rimLightCornerRadius = cornerRadiusDip;
            // Top/bottom caps are height-invariant when the corner radius is
            // fixed. The straight side bands are vertically uniform, so a
            // one-row bitmap can be stretched with the growing height. This
            // lets the whole rim light follow every animation frame cheaply.
            int sideH = Math.Max(h, end * 2 + rim * 8);
            Band[] lightBands = new Band[4];
            lightBands[0] = new Band { x = 0, y = 0, w = w, h = end };
            lightBands[1] = new Band { x = 0, y = h - end, w = w, h = end };
            lightBands[2] = new Band { x = 0, y = sideH / 2, w = rim, h = 1 };
            lightBands[3] = new Band { x = w - rim, y = sideH / 2, w = rim, h = 1 };
        // Front light from upper-left; H is the half vector with view (0,0,1).
        const double lx = -0.419, ly = -0.579, lz = 0.699;
        const double hx = -0.2273, hy = -0.3141, hz = 0.9218;
        const double flatHalf = 0.9218;
        for (int i = 0; i < 4; i++)
        {
            var band = lightBands[i];
            if (band.w <= 0 || band.h <= 0)
            {
                rimLightImages[i] = null;
                rimLightPixels[i] = null;
                rimLights[i].Source = null;
                rimLights[i].Width = 0;
                rimLights[i].Height = 0;
                continue;
            }
            if (rimLightImages[i] == null || rimLightImages[i].PixelWidth != band.w ||
                rimLightImages[i].PixelHeight != band.h)
            {
                rimLightImages[i] = new M.Imaging.WriteableBitmap(band.w, band.h, 96, 96,
                                                                  M.PixelFormats.Pbgra32, null);
                rimLightPixels[i] = new byte[band.w * band.h * 4];
            }
            var output = rimLightPixels[i];
            Array.Clear(output, 0, output.Length);
            for (int ly2 = 0; ly2 < band.h; ly2++)
                for (int lx2 = 0; lx2 < band.w; lx2++)
                {
                    int x = band.x + lx2, y = band.y + ly2;
                    double nx, ny, inward;
                    int geomH = i < 2 ? h : sideH;
                    if (!RimDepthNormal(x, y, w, geomH, radius, out nx, out ny, out inward))
                        continue;
                    double depth = inward / scale;
                    if (depth <= .15 || depth >= RimWidth)
                        continue;
                    double slope;
                    if (depth < RimPeakDepth)
                    {
                        double t = depth / RimPeakDepth;
                        slope = RimLightHeight * 6 * t * (1 - t) / RimPeakDepth;
                    }
                    else
                    {
                        double u = (depth - RimPeakDepth) / (RimWidth - RimPeakDepth);
                        slope = -RimLightHeight * 6 * u * (1 - u) / (RimWidth - RimPeakDepth);
                    }
                    double nhx = slope * nx, nhy = slope * ny;
                    double inv = 1.0 / Math.Sqrt(1 + nhx * nhx + nhy * nhy);
                    double Nx = nhx * inv, Ny = nhy * inv, Nz = inv;
                    double ndh = Math.Max(0, Nx * hx + Ny * hy + Nz * hz);
                    double spec = Math.Pow(ndh, 34) - Math.Pow(flatHalf, 34);
                    if (spec < 0)
                        spec = 0;
                    double ndl = Nx * lx + Ny * ly + Nz * lz;
                    double edgeFade = Smooth(0, .8, depth);
                    // Directional specular from the surface normals: a bright
                    // upper-left turn, top edge stronger than the sides, and
                    // almost nothing on the bottom/right. No straight "bar".
                    double diagonal = Math.Max(0, nx * .70710678 + ny * .70710678);
                    double cornerFocus = Math.Pow(diagonal, 3);
                    double topness = Math.Max(0, -ny);
                    double leftness = Math.Max(0, -nx);
                    double focus = Math.Min(1.0, .35 * Math.Pow(topness, 1.2) +
                                                .18 * Math.Pow(leftness, 1.5) +
                                                .50 * cornerFocus);
                    double highlight = spec * (slope > 0 ? .95 : .05) * edgeFade * focus;
                    double innerFade = Smooth(RimPeakDepth * 1.1, RimPeakDepth + 2.0, depth) *
                                       (1 - Smooth(RimWidth - 2.5, RimWidth, depth));
                    double shade = innerFade * Math.Max(0, lz - ndl) * .42;
                    double opposing = innerFade * Math.Max(0, ndl - lz) * .18;
                    double a = 0, pr = 0, pg = 0, pb = 0;
                    if (shade > 0)
                    {
                        double sa = Math.Min(.18, shade);
                        pr = .012 * sa;
                        pg = .016 * sa;
                        pb = .028 * sa;
                        a = sa;
                    }
                    if (highlight > 0)
                    {
                        double ha = Math.Min(.32, highlight);
                        pr = pr * (1 - ha) + .93 * ha;
                        pg = pg * (1 - ha) + .96 * ha;
                        pb = pb * (1 - ha) + 1.0 * ha;
                        a = a * (1 - ha) + ha;
                    }
                    if (opposing > 0)
                    {
                        double oa = Math.Min(.07, opposing);
                        pr = pr * (1 - oa) + .82 * oa;
                        pg = pg * (1 - oa) + .88 * oa;
                        pb = pb * (1 - oa) + .98 * oa;
                        a = a * (1 - oa) + oa;
                    }
                    int dest = (ly2 * band.w + lx2) * 4;
                    output[dest] = (byte)Math.Round(Math.Max(0, Math.Min(1, pb)) * 255);
                    output[dest + 1] = (byte)Math.Round(Math.Max(0, Math.Min(1, pg)) * 255);
                    output[dest + 2] = (byte)Math.Round(Math.Max(0, Math.Min(1, pr)) * 255);
                    output[dest + 3] = (byte)Math.Round(Math.Max(0, Math.Min(1, a)) * 255);
                }
            rimLightImages[i].WritePixels(new W.Int32Rect(0, 0, band.w, band.h), output, band.w * 4, 0);
            rimLights[i].Source = rimLightImages[i];
        }
        }
        // Layout every call (even when the bitmaps were cached) so the caps
        // and the stretched side bands follow every height-animation frame.
        double wDip = w / scale;
        double topH = end / scale;
        double rimDip = rim / scale;
        double midDip = middle / scale;
        rimLights[0].Width = wDip;
        rimLights[0].Height = topH;
        C.Canvas.SetLeft(rimLights[0], 0);
        C.Canvas.SetTop(rimLights[0], 0);
        rimLights[1].Width = wDip;
        rimLights[1].Height = topH;
        C.Canvas.SetLeft(rimLights[1], 0);
        C.Canvas.SetTop(rimLights[1], (h - end) / scale);
        rimLights[2].Width = rimDip;
        rimLights[2].Height = midDip;
        C.Canvas.SetLeft(rimLights[2], 0);
        C.Canvas.SetTop(rimLights[2], topH);
        rimLights[3].Width = rimDip;
        rimLights[3].Height = midDip;
        C.Canvas.SetLeft(rimLights[3], (w - rim) / scale);
        C.Canvas.SetTop(rimLights[3], topH);
    }
}

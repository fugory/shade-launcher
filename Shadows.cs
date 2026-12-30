using System;
using C = System.Windows.Controls;
using M = System.Windows.Media;

partial class Shade
{
    // Soft panel shadows are drawn into a fixed-resolution, fixed-position
    // bitmap instead of resizing three BlurEffect borders every frame. WPF's
    // effect cache reappears/renders at a different sampling grid when its
    // source height changes, which made the straight left/right shadow edges
    // flip by one or two luminance levels every frame. The analytic shadow
    // below keeps the side fringes fixed and only moves the bottom edge.
    C.Image shadowLayer;
    M.Imaging.WriteableBitmap shadowBitmap;
    byte[] shadowPixels;
    int shadowBufW, shadowBufH;
    double shadowScale, shadowDpi;
    double shadowCapacityDip;
    double paintedWidth, paintedHeight, paintedRadius, paintedAmbient;

    const int ShadowSubsample = 4;
    // WPF BlurEffect radius maps to a Gaussian falloff whose visible fringe is
    // about two standard deviations; Radius/2 matches the previous shadows.
    const double FarShadowSigma = 10.0;
    const double NearShadowSigma = 2.5;
    const double AmbientShadowSigma = 9.0;
    const double FarShadowOpacity = .29;
    const double NearShadowOpacity = .21;

    void InitShadowLayer()
    {
        if (panel == null)
            return;
        shadowLayer = panel.FindName("ShadowLayer") as C.Image;
        if (shadowLayer == null || surface == null)
            return;
        shadowLayer.RenderTransform = reveal;
        surface.SizeChanged += (s, e) => UpdateShadowLayer();
    }

    static double ShadowCoverage(double distance, double sigma)
    {
        if (sigma <= .001)
            return distance <= 0 ? 1 : 0;
        double z = distance / sigma;
        if (z >= 8)
            return 0;
        if (z <= -8)
            return 1;
        // Logistic approximation to the Gaussian edge response Phi(-d/sigma).
        return 1.0 / (1.0 + Math.Exp(1.702 * z));
    }

    static double RoundedRectDistance(double px, double py,
                                      double x0, double y0, double x1, double y1, double radius)
    {
        if (x1 <= x0 || y1 <= y0)
            return 1e9;
        radius = Math.Max(0, Math.Min(radius, Math.Min((x1 - x0) / 2, (y1 - y0) / 2)));
        double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        double hx = (x1 - x0) / 2 - radius, hy = (y1 - y0) / 2 - radius;
        double dx = Math.Abs(px - cx) - hx, dy = Math.Abs(py - cy) - hy;
        double ox = Math.Max(dx, 0), oy = Math.Max(dy, 0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0) - radius;
    }

    static void AddShadowLayer(double coverage, double opacity,
                               double sr, double sg, double sb,
                               ref double a, ref double r, ref double g, ref double b)
    {
        if (coverage <= 0 || opacity <= 0)
            return;
        double la = coverage * opacity;
        r = sr * la + r * (1 - la);
        g = sg * la + g * (1 - la);
        b = sb * la + b * (1 - la);
        a = la + a * (1 - la);
    }

    static byte ShadowByte(double v)
    {
        return (byte)Math.Max(0, Math.Min(255, Math.Round(v * 255.0)));
    }

    void ConfigureShadowLayer(double capacityDip)
    {
        if (shadowLayer == null || surface == null)
            return;
        double contentWpx = surface.Width * scale + (ShadowPadLeft + ShadowPadRight) * dpi;
        double contentHpx = capacityDip * scale + (ShadowPadTop + ShadowPadBottom) * dpi;
        shadowLayer.Width = contentWpx / dpi;
        shadowLayer.Height = contentHpx / dpi;
        C.Canvas.SetLeft(shadowLayer, 0);
        C.Canvas.SetTop(shadowLayer, 0);
        M.RenderOptions.SetBitmapScalingMode(shadowLayer, M.BitmapScalingMode.Linear);
        shadowBufW = (int)Math.Ceiling(contentWpx / ShadowSubsample);
        shadowBufH = (int)Math.Ceiling(contentHpx / ShadowSubsample);
        shadowBitmap = new M.Imaging.WriteableBitmap(shadowBufW, shadowBufH, 96, 96,
                                                     M.PixelFormats.Pbgra32, null);
        shadowPixels = new byte[shadowBufW * shadowBufH * 4];
        paintedHeight = 0; // A new bitmap has no cached pixels.
        shadowLayer.Source = shadowBitmap;
        shadowScale = scale;
        shadowDpi = dpi;
        shadowCapacityDip = capacityDip;
        UpdateRevealOrigin();
    }

    void UpdateShadowLayer()
    {
        if (surface == null || shadowLayer == null)
            return;
        double bodyH = surface.ActualHeight;
        if (bodyH <= 0)
            return;
        double needed = Math.Max(NominalBodyHeight, bodyH + 24);
        bool needConfig = shadowBitmap == null ||
                          Math.Abs(scale - shadowScale) > .0001 ||
                          Math.Abs(dpi - shadowDpi) > .0001 ||
                          needed > shadowCapacityDip + .1;
        if (needConfig)
        {
            double cap = shadowBitmap == null
                ? Math.Max(NominalBodyHeight, bodyH + 24)
                : Math.Max(needed, shadowCapacityDip + 32);
            ConfigureShadowLayer(cap);
        }
        if (shadowBitmap == null || shadowPixels == null)
            return;

        double W = surface.ActualWidth, H = bodyH;
        double radius = cornerRadiusDip;
        double ambient = ambientShown;
        // Window position does not affect this local bitmap.
        if (W == paintedWidth && H == paintedHeight &&
            radius == paintedRadius && ambient == paintedAmbient)
            return;
        double originX = ShadowPadLeft * dpi;
        double originY = ShadowPadTop * dpi;
        double invScale = 1.0 / scale;
        int stride = shadowBufW * 4;
        // At least half a layer's height from either end, dx <= dy
        // even on its centre line. All three distances then depend only
        // on y. Allow for the near layer's inset and the ambient expansion.
        double inset = H / 2 + 3;
        Array.Clear(shadowPixels, 0, shadowPixels.Length);
        for (int by = 0; by < shadowBufH; by++)
        {
            double py = ((by + .5) * ShadowSubsample - originY) * invScale;
            int centre = -1;
            for (int bx = 0; bx < shadowBufW; bx++)
            {
                double px = ((bx + .5) * ShadowSubsample - originX) * invScale;
                int at = by * stride + bx * 4;
                if (px >= inset && px <= W - inset)
                {
                    if (centre >= 0)
                    {
                        shadowPixels[at] = shadowPixels[centre];
                        shadowPixels[at + 1] = shadowPixels[centre + 1];
                        shadowPixels[at + 2] = shadowPixels[centre + 2];
                        shadowPixels[at + 3] = shadowPixels[centre + 3];
                        continue;
                    }
                    centre = at;
                }
                double a = 0, r = 0, g = 0, b = 0;
                // Same paint order as the XAML layers: AmbientGlow, then the
                // far and near drop shadows.
                AddShadowLayer(
                    ShadowCoverage(RoundedRectDistance(px, py, -3, 0, W + 3, H + 6, radius),
                                   AmbientShadowSigma),
                    ambient, 207 / 255.0, 225 / 255.0, 255 / 255.0,
                    ref a, ref r, ref g, ref b);
                AddShadowLayer(
                    ShadowCoverage(RoundedRectDistance(px, py, 0, 7, W, H + 7, radius),
                                   FarShadowSigma),
                    FarShadowOpacity, 5 / 255.0, 8 / 255.0, 16 / 255.0,
                    ref a, ref r, ref g, ref b);
                AddShadowLayer(
                    ShadowCoverage(RoundedRectDistance(px, py, 2.5, 2, W - 2.5, H + 1.8, radius),
                                   NearShadowSigma),
                    NearShadowOpacity, 3 / 255.0, 5 / 255.0, 10 / 255.0,
                    ref a, ref r, ref g, ref b);
                if (a <= 0.0005)
                    continue;
                shadowPixels[at] = ShadowByte(b);
                shadowPixels[at + 1] = ShadowByte(g);
                shadowPixels[at + 2] = ShadowByte(r);
                shadowPixels[at + 3] = ShadowByte(a);
            }
        }
        shadowBitmap.WritePixels(new System.Windows.Int32Rect(0, 0, shadowBufW, shadowBufH),
                                 shadowPixels, stride, 0);
        paintedWidth = W;
        paintedHeight = H;
        paintedRadius = radius;
        paintedAmbient = ambient;
    }
}

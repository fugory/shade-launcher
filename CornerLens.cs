using System;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using Forms = System.Windows.Forms;

partial class Shade
{
    const int Radius = 23;
    readonly C.Image[] corners = new C.Image[4];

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
        if (lenses && panel.IsVisible)
            StartLenses();
        else
            StopLenses();
    }
    void InitLenses()
    {
        var grid = (C.Grid)panel.FindName("Lenses");
        for (int i = 0; i < 4; i++)
        {
            corners[i] = new C.Image {
                Width = Radius, Height = Radius, Stretch = M.Stretch.Fill,
                HorizontalAlignment = (i % 2 == 0 ? W.HorizontalAlignment.Left : W.HorizontalAlignment.Right),
                VerticalAlignment = (i < 2 ? W.VerticalAlignment.Top : W.VerticalAlignment.Bottom)
            };
            grid.Children.Add(corners[i]);
        }
        panel.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.F6 && !e.IsRepeat)
            {
                ToggleLenses();
                e.Handled = true;
            }
        };
    }
    void StartLenses()
    {
        if (!lenses || !blurEnabled || !panel.IsVisible)
            return;
        PaintLenses();
    }
    void StopLenses()
    {

        foreach (var corner in corners)
            if (corner != null)
                corner.Source = null;
    }
    struct Ray
    {
        public int source, destination, alpha;
        public double fx, fy, reflection;
    }
    readonly Ray[][] rays = new Ray[4][];
    readonly M.Imaging.WriteableBitmap[] images = new M.Imaging.WriteableBitmap[4];
    byte[] cornerPixels;
    int mapWidth, mapHeight, mapRadius, mapStride;
    double mapScale;
    void MapLenses(int w, int h, int r)
    {
        mapWidth = w;
        mapHeight = h;
        mapRadius = r;
        mapScale = scale;
        mapStride = reader.Stride;
        cornerPixels = new byte[r * r * 4];
        for (int i = 0; i < 4; i++)
        {
            bool right = (i & 1) != 0, bottom = i >= 2;
            var map = new System.Collections.Generic.List<Ray>();
            for (int y = 0; y < r; y++)
                for (int x = 0; x < r; x++)
                {
                    double dx = right ? x + .5 : x + .5 - r, dy = bottom ? y + .5 : y + .5 - r;
                    double distance = Math.Sqrt(dx * dx + dy * dy), depth = (r - distance) / scale;
                    if (depth <= 1 || depth >= 10)
                        continue;
                    double t = (depth - 1) / 9;
                    double arc = Math.Sin(Math.PI * t);
                    double taper = Math.Min(1, Math.Min(Math.Abs(dx), Math.Abs(dy)) / (r * .38));
                    double displacement = 7.2 * scale * arc * taper * (1.2 - .45 * t);
                    double px = Math.Max(
                        0, Math.Min(w - 1.001, (right ? w - r : 0) + x + dx / distance * displacement));
                    double py = Math.Max(
                        0, Math.Min(h - 1.001, (bottom ? h - r : 0) + y + dy / distance * displacement));
                    int ix = (int)px, iy = (int)py;
                    double facing = Math.Max(0, (-dx * .6 - dy * .8) / distance);
                    map.Add(new Ray { source = iy * reader.Stride + ix * 4, destination = (y * r + x) * 4,
                                      fx = px - ix, fy = py - iy, alpha = (int)(143 * arc * taper),
                                      reflection = 16 * facing * (1 - t) * (1 - t) });
                }
            rays[i] = map.ToArray();
            images[i] = new M.Imaging.WriteableBitmap(r, r, 96, 96, M.PixelFormats.Pbgra32, null);
        }
    }
    void PaintLenses()
    {
        if (reader.Pixels == null || !blurEnabled)
            return;
        int w = reader.Width, h = reader.Height,
            r = Math.Min(Math.Min(w, h) / 2, (int)Math.Round(Radius * scale));
        if (r < 2)
            return;
        if (mapWidth != w || mapHeight != h || mapRadius != r || mapScale != scale ||
            mapStride != reader.Stride)
            MapLenses(w, h, r);
        var p = reader.Pixels;
        for (int i = 0; i < 4; i++)
        {
            Array.Clear(cornerPixels, 0, cornerPixels.Length);
            foreach (var ray in rays[i])
            {
                for (int c = 0; c < 3; c++)
                {
                    int k = ray.source + c;
                    double top = p[k] + ray.fx * (p[k + 4] - p[k]);
                    k += reader.Stride;
                    double low = p[k] + ray.fx * (p[k + 4] - p[k]);
                    cornerPixels[ray.destination + c] =
                        (byte)((18 + ray.reflection + .53 * (top + ray.fy * (low - top))) * ray.alpha / 255);
                }
                cornerPixels[ray.destination + 3] = (byte)ray.alpha;
            }
            images[i].WritePixels(new W.Int32Rect(0, 0, r, r), cornerPixels, r * 4, 0);
            corners[i].Source = images[i];
        }
    }
}

using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Windows.Forms;

// All operations run on the UI thread, including the nested OLE drag loop.
sealed class DragFiles : IDisposable
{
    internal static readonly DragFiles Current =
        new DragFiles(Path.Combine(Path.GetTempPath(), "ShadeLauncher-Drag"));
    readonly string root;
    readonly Dictionary<string, DateTime> pending = new Dictionary<string, DateTime>();
    readonly Timer retry = new Timer { Interval = 5000 };
    internal DragFiles(string directory)
    {
        root = directory;
        retry.Tick += (s, e) => Sweep(DateTime.UtcNow);
    }

    bool SafeDirectory()
    {
        return Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0;
    }

    public string Write(Bitmap image, MemoryStream png = null)
    {
        Directory.CreateDirectory(root);
        if (!SafeDirectory())
            throw new IOException("无法使用截图临时目录。");
        var path = Path.Combine(root, "shade-" + Guid.NewGuid().ToString("N") + ".png");
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        pending[path] = DateTime.MaxValue;
        try
        {
            using (stream)
            {
                if (png == null)
                    image.Save(stream, ImageFormat.Png);
                else
                {
                    image.Save(png, ImageFormat.Png);
                    png.WriteTo(stream);
                    png.Position = 0;
                }
            }
            return path;
        }
        catch
        {
            Finish(path, false);
            throw;
        }
    }

    public void Finish(string path, bool sent)
    {
        if (path == null || !pending.ContainsKey(path))
            return;
        pending[path] = sent ? DateTime.UtcNow.AddMinutes(2) : DateTime.MinValue;
        if (!sent)
            Remove(path);
        if (pending.Count != 0)
            retry.Start();
    }

    void Remove(string path)
    {
        try
        {
            if (!SafeDirectory())
                return;
            File.Delete(path);
            pending.Remove(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    void Sweep(DateTime now)
    {
        foreach (var path in new List<string>(pending.Keys))
            if (pending[path] <= now)
                Remove(path);
        if (pending.Count == 0)
            retry.Stop();
    }

    // Run once after acquiring Shade's single-instance mutex.
    public void Recover()
    {
        try
        {
            if (!SafeDirectory())
                return;
            foreach (var path in Directory.GetFiles(root, "shade-*.png"))
            {
                var name = Path.GetFileName(path);
                Guid id;
                if (name.Length != 42 || !name.StartsWith("shade-", StringComparison.Ordinal) ||
                    !name.EndsWith(".png", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(name.Substring(6, 32), "N", out id))
                    continue;
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    continue;
                pending[path] = DateTime.MinValue;
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        Sweep(DateTime.UtcNow);
        if (pending.Count != 0)
            retry.Start();
    }

    public void Dispose()
    {
        Sweep(DateTime.MaxValue);
        retry.Dispose();
    }

    internal static bool Check()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ShadeTest-" + Guid.NewGuid().ToString("N"));
        using (var image = new Bitmap(32, 32)) using (var files = new DragFiles(folder))
        {
            string sent = files.Write(image);
            files.Finish(sent, true);
            string active = files.Write(image);
            string locked = files.Write(image);
            using (var handle = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                files.Finish(locked, false);
                if (!File.Exists(locked) || !File.Exists(sent))
                    return false;
            }
            files.Sweep(DateTime.UtcNow.AddMinutes(3));
            if (File.Exists(locked) || File.Exists(sent) || !File.Exists(active))
                return false;
            string leftover = files.Write(image);
            files.Finish(leftover, true);
            string unrelated = Path.Combine(folder, "shade-unrelated.png");
            File.WriteAllText(unrelated, "fixture");
            try
            {
                using (var restarted = new DragFiles(folder)) restarted.Recover();
                if (!File.Exists(unrelated))
                    return false;
            }
            finally
            {
                File.Delete(unrelated);
            }
            if (File.Exists(leftover))
                return false;
            string exit = files.Write(image);
            files.Finish(exit, true);
            using (var check = new DragFiles(folder))
            {
                var onExit = check.Write(image);
                check.Finish(onExit, true);
                check.Sweep(DateTime.MaxValue);
                if (File.Exists(onExit))
                    return false;
            }
        }
        Directory.Delete(folder, false);
        return true;
    }
}

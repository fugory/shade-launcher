using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Drawing;

static class Catalog
{
    public const string Prefix = @"shell:AppsFolder\";
    public static void AddPackaged(List<Entry> list)
    {
        object shell = null, folder = null, items = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            folder = ((dynamic)shell).NameSpace("shell:AppsFolder");
            items = ((dynamic)folder).Items();
            foreach (dynamic item in (dynamic)items)
            {
                try
                {
                    string id = item.Path;
                    if (id == null || !Regex.IsMatch(id, @"^[a-zA-Z0-9._-]+![a-zA-Z0-9._-]+$"))
                        continue;
                    string name = item.Name;
                    if (!string.IsNullOrWhiteSpace(name))
                        list.Add(new Entry(
                            name, Prefix + id,
                            name.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase) ? "gpt chatgpt" : "",
                            25));
                }
                catch (COMException)
                {
                }
                finally
                {
                    Release(item);
                }
            }
        }
        catch (COMException)
        {
        }
        finally
        {
            Release(items);
            Release(folder);
            Release(shell);
        }
    }
    static void Release(object o)
    {
        if (o != null && Marshal.IsComObject(o))
            Marshal.ReleaseComObject(o);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHParseDisplayName(string name, IntPtr ctx, out IntPtr pidl, uint flags, IntPtr attrs);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(IntPtr pidl, uint attrs, IntPtr result, uint size, uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);
    public static Icon GetIcon(string path)
    {
        if (!path.StartsWith(Prefix, StringComparison.Ordinal))
            return Icon.ExtractAssociatedIcon(path);
        IntPtr id;
        if (SHParseDisplayName(path, IntPtr.Zero, out id, 0, IntPtr.Zero) != 0)
            return null;
        IntPtr buf = Marshal.AllocHGlobal(704);
        try
        {
            if (SHGetFileInfo(id, 0, buf, 704, 0x108) == IntPtr.Zero)
                return null;
            var h = Marshal.ReadIntPtr(buf);
            if (h == IntPtr.Zero)
                return null;
            try
            {
                return (Icon)Icon.FromHandle(h).Clone();
            }
            finally
            {
                DestroyIcon(h);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(id);
            Marshal.FreeHGlobal(buf);
        }
    }
}
sealed class Usage
{
    readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    readonly string file;
    readonly List<string> recent = new List<string>();
    public List<Entry> Recent(List<Entry> all)
    {
        return recent.Select(key => all.FirstOrDefault(a => a.baseName == key))
            .Where(a => a != null)
            .ToList();
    }
    public Usage(string path)
    {
        file = path;
        try
        {
            if (File.Exists(file))
                foreach (var line in File.ReadAllLines(file))
                {
                    var pair = line.Split('\t');
                    int count;
                    if (pair.Length == 3 && pair[2] == "recent" && !recent.Contains(pair[0]) &&
                        recent.Count < 24)
                        recent.Add(pair[0]);
                    if (pair.Length >= 2 && int.TryParse(pair[1], out count) && count > 0)
                        counts[pair[0]] = count;
                }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
    public void Record(Entry app)
    {
        recent.Remove(app.baseName);
        recent.Insert(0, app.baseName);
        if (recent.Count > 24)
            recent.RemoveAt(24);
        int n;
        counts.TryGetValue(app.baseName, out n);
        counts[app.baseName] = Math.Min(n, 999999) + 1;
        Save();
    }
    public void Clear()
    {
        counts.Clear();
        recent.Clear();
        Save();
    }
    void Save()
    {
        if (file == null)
            return;
        var temp = file + ".new";
        File.WriteAllLines(
            temp,
            recent.Where(counts.ContainsKey)
                .Select(k => k + "\t" + counts[k] + "\trecent")
                .Concat(counts.Where(p => !recent.Contains(p.Key)).Select(p => p.Key + "\t" + p.Value)));
        if (File.Exists(file))
            File.Replace(temp, file, null);
        else
            File.Move(temp, file);
    }
    // Keep a visible choice when it still qualifies in this match tier,
    // even if a background update pushed it just past the display limit.
    static List<Entry> Top(IEnumerable<Entry> ordered, int limit, Entry keep)
    {
        var result = new List<Entry>(limit);
        foreach (var app in ordered)
        {
            if (result.Count < limit)
                result.Add(app);
            else if (app.SameTarget(keep))
            {
                result[limit - 1] = app;
                break;
            }
            if (app.SameTarget(keep))
                keep = null;
            if (result.Count == limit && keep == null)
                break;
        }
        return result;
    }
    public List<Entry> Results(IEnumerable<Entry> apps, string q, Entry keep = null)
    {
        if (q.Length == 0)
            return new List<Entry>();
        var ranked = apps.Select(app =>
                                 {
                                     int n;
                                     counts.TryGetValue(app.baseName, out n);
                                     int score = app.Score(q);
                                     return new { app, score, group = score - app.rank, n };
                                 })
                         .Where(x => x.score >= 0)
                         .OrderByDescending(x => x.group)
                         .ThenByDescending(x => x.n)
                         .ThenByDescending(x => x.score)
                         .ThenBy(x => x.app.name.Length)
                         .ToList();
        var result = Top(ranked.Where(x => x.score >= 500).Select(x => x.app), 6, keep);
        if (result.Count == 0 && q.Length >= 3 && q.Length <= 64 && q.All(c => c >= 'a' && c <= 'z'))
        {
            var corrections = new List<Tuple<Entry, int, int>>();
            foreach (var app in apps)
            {
                int score = Spelling.Score(app, q);
                if (score <= 0)
                    continue;
                int n;
                counts.TryGetValue(app.baseName, out n);
                corrections.Add(Tuple.Create(app, score, n));
            }
            if (corrections.Count > 0)
                return Top(corrections.OrderByDescending(x => x.Item2)
                    .ThenByDescending(x => x.Item3)
                    .ThenByDescending(x => x.Item1.rank)
                    .ThenBy(x => x.Item1.name.Length)
                    .Select(x => x.Item1), 3, keep);
        }
        if (result.Count == 0 && q.Length >= 3)
            result = Top(ranked.Where(x => x.app.initials.StartsWith(q.Substring(0, 1)))
                         .Select(x => x.app), 3, keep);
        return result;
    }
}

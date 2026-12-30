using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Diagnostics;
class SearchBench
{
    static object Call(Type t, string method, object target, params object[] args)
    {
        return t
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance |
                                   BindingFlags.Static)
            .Invoke(target, args);
    }
    static object Field(object obj, string key)
    {
        return obj.GetType().GetField(key).GetValue(obj);
    }
    static string[] groups = { "chat wx jsb ps dsh edge steam wor word 微信 w we ch cha",
                               "caht chatt chqt egde stema wrok deepsek weixni cahgtpt",
                               "zzzz xyzxyz qqqqqq zzzzzzzzz uvwxyzz" };
    static string[] names = { "normal", "typo", "miss" };
    static void Main(string[] files)
    {
        var src = Assembly.LoadFile(System.IO.Path.GetFullPath(files[0]));
        var index = (IList)Call(src.GetType("Shade"), "Index", null);
        Console.WriteLine("Index " + index.Count);
        var runs = new List<Func<string, IList>>();
        foreach (var f in files)
        {
            var a = Assembly.LoadFile(System.IO.Path.GetFullPath(f));
            var entry = a.GetType("Entry");
            var usage = a.GetType("Usage");
            var items = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(entry));
            foreach (var x in index)
            {
                var copy = Activator.CreateInstance(entry, Field(x, "name"), Field(x, "path"),
                                                    Field(x, "keys"), Field(x, "rank"));
                entry.GetField("keys").SetValue(copy, Field(x, "keys"));
                items.Add(copy);
            }
            var u = Activator.CreateInstance(usage, new object[] { null });
            var norm = entry.GetMethod("Norm");
            var results = usage.GetMethod("Results");
            // Compare builds with and without the optional refresh anchor.
            var arguments = new object[results.GetParameters().Length];
            arguments[0] = items;
            Func<string, IList> run = q =>
            {
                arguments[1] = norm.Invoke(null, new object[] { q });
                return (IList)results.Invoke(u, arguments);
            };
            var saved = items.Cast<object>().ToArray();
            runs.Add(run);
            if (a.GetType("Spelling") != null)
            {
                var target = Activator.CreateInstance(entry, "ChatGPT", "app", "", 10);
                var second = Activator.CreateInstance(entry, "ChatRoom", "app2", "", 10);
                var exact = Activator.CreateInstance(entry, "Caht", "app3", "", 10);
                Func<string, bool> correct = q =>
                    (int)Call(a.GetType("Spelling"), "Score", null, target, q) > 0;
                if (!correct("caht") || !correct("chtagpt") || !correct("cahgtpt") || !correct("chatgt") ||
                    !correct("cchat") || !correct("chqt") || !correct("hca") || correct("chaxtx") ||
                    correct("cxa") || correct("zzztgpt"))
                    throw new Exception("edit threshold");
                items.Clear();
                items.Add(target);
                items.Add(second);
                if (run("cx").Count != 0 || run("cxa").Count != 0 || run("caht")[0] != target)
                    throw new Exception("short or tie");
                Call(usage, "Record", u, second);
                if (run("caht")[0] != second)
                    throw new Exception("frequency");
                items.Add(exact);
                if (run("caht")[0] != exact)
                    throw new Exception("exact");
                Call(usage, "Clear", u);
                items.Clear();
                foreach (var x in saved)
                    items.Add(x);
                Console.WriteLine("Boundary, ranking, short inputs OK");
            }
            Console.WriteLine(f + " " + new System.IO.FileInfo(f).Length);
            foreach (var q in (groups[1] + " cht wx dsh chat").Split(' '))
            {
                var r = run(q);
                Console.Write(q + "=" + (r.Count > 0 ? Field(r[0], "name") : "-") + " ");
            }
            Console.WriteLine();
        }
        if (runs.Count == 2)
        {
            var prefixes =
                index.Cast<object>()
                    .Select(x => (string)Field(x, "baseName"))
                    .Where(x => x.Length > 0)
                    .SelectMany(x =>
                                    Enumerable.Range(1, Math.Min(x.Length, 8)).Select(n => x.Substring(0, n)))
                    .Distinct()
                    .ToArray();
            foreach (var q in prefixes)
            {
                var first = runs[0](q).Cast<object>().Select(x => Field(x, "name"));
                var second = runs[1](q).Cast<object>().Select(x => Field(x, "name"));
                if (!first.SequenceEqual(second))
                    throw new Exception("changed prefix: " + q);
            }
            Console.WriteLine("Identical prefix lists " + prefixes.Length);
        }
        for (int g = 0; g < groups.Length; g++)
        {
            var queries = groups[g].Split(' ');
            var samples = runs.Select(x => new List<double>()).ToArray();
            for (int round = 0; round < 12; round++)
                for (int i = 0; i < runs.Count; i++)
                {
                    int v = (i + round) % runs.Count;
                    var sw = Stopwatch.StartNew();
                    for (int j = 0; j < 120; j++)
                        runs[v](queries[j % queries.Length]);
                    sw.Stop();
                    if (round >= 2)
                        samples[v].Add(sw.Elapsed.TotalMilliseconds / 120);
                }
            for (int v = 0; v < runs.Count; v++)
            {
                var x = samples[v];
                x.Sort();
                Console.WriteLine(names[g] + " " + files[v] + " median ms/query " +
                                  ((x[4] + x[5]) / 2).ToString("F4"));
            }
        }
    }
}

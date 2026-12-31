using System.IO;
using System.Diagnostics;
using CanIDelete;

// Local repeatable workload. Times are informational, not test thresholds.
static class CacheBenchmark
{
    public static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("CanIDelete-Cached-").FullName;
        string target = Path.Combine(dir, "foto.png");
        var cache = new ScanCache();
        var docs = Enumerable.Range(0, 300).Select(i => Path.Combine(dir, $"pagina{i}.html")).ToArray();
        var body = string.Concat(Enumerable.Repeat("<p>Un texto breve que se utiliza para la prueba.</p>\r\n", 600)) + "<img src='foto.png'>";
        Report Scan() => Scanner.Run(target, dir, default, session: cache);
        try
        {
            File.WriteAllText(target, "img");
            foreach (var doc in docs) File.WriteAllText(doc, body);
            if (Scan().Matches.Count != docs.Length) throw new Exception("invalid benchmark data");
            List<long> full = [], reuse = [];
            for (int i = 0; i < 5; i++)
            {
                cache.Clear();
                var t = Stopwatch.StartNew();
                var a = Scan();
                full.Add(t.ElapsedMilliseconds);
                t.Restart();
                var b = Scan();
                reuse.Add(t.ElapsedMilliseconds);
                if (b.Reused != docs.Length || !a.Matches.SequenceEqual(b.Matches)) throw new Exception("results differ");
            }
            Console.WriteLine($"300 HTML, mediana de 5 repeticiones: lectura completa {full.Order().ElementAt(2)} ms, reutilización {reuse.Order().ElementAt(2)} ms");
            File.WriteAllText(docs[0], body.Replace("foto.png", "otra.png"));
            File.Delete(docs[1]);
            var changed = Scan();
            if (changed.Matches.Count != 298 || changed.Broken.Count != 1 || changed.Reused != 298) throw new Exception("stale references");
            Console.WriteLine("OK 298 referencias conservadas, una rota y un origen eliminado");
        }
        finally
        {
            foreach (var file in docs) File.Delete(file);
            File.Delete(target);
            Directory.Delete(dir, false);
        }
    }
}

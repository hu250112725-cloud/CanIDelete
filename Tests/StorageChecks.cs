using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CanIDelete;

static class StorageChecks
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateHardLink(string newPath,string original,IntPtr reserved);

    sealed class CancelOnWrite(CancellationTokenSource cts) : IProgress<string>
    {
        public void Report(string value) => cts.Cancel();
    }

    public static void Run(Action<bool,string> check)
    {
        var test = Directory.CreateTempSubdirectory("CanIDelete-Storage-").FullName;
        string root = Directory.CreateDirectory(Path.Combine(test,"Prueba")).FullName;
        string p(string name) => Path.GetFullPath(Path.Combine(root,name));
        void Write(string name,string value) => File.WriteAllText(p(name),value);
        string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        Report Scan() => Scanner.Run(root,root,default);
        void Fails<T>(Action action,string label) where T : Exception
        {
            try { action(); }
            catch (T) { check(true,label); return; }
            throw new Exception(label);
        }
        Directory.CreateDirectory(p("art"));
        Write("main.md","[style](style.css) [external](../outside.dat) [lost](missing.mp3) [hidden](.env)");
        Write("style.css","@import 'other.css'; a{background:url(art/a.bin)}");
        Write("other.css","@import 'style.css';");
        Write("screen.html","<img src='art/b.bin'><img src='art/b.bin'>");
        Write("art/a.bin","abc123");
        Write("art/b.bin","abc123");
        Write("art/c.xyz","abc123");
        Write("art/d.bin","abc321");
        Write("zero1.bin","");
        Write("zero2.bin","");
        Write("old1","dos");
        Write("old2","dos");
        Write("key.pem","sensible");
        Write(".env","KEY=demo");
        Write("../outside.dat","externo");
        var hard = CreateHardLink(p("alias"),p("old2"),IntPtr.Zero);
        var r = Scan();
        check(r.Inventory.Count == (hard ? 15 : 14) && !r.Inventory.ContainsKey(p("../outside.dat")), "inventario limitado al alcance");
        check(r.TotalBytes == Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).Sum(x => new FileInfo(x).Length)
              && r.Sizes.Sum(s => s.Bytes) == r.TotalBytes && r.UnusedBytes < r.TotalBytes, "tamaños lógicos por categoría y usos");
        check(r.UseCount(p("art/a.bin")) == 1 && r.UseCount(p("art/b.bin")) == 1, "una referencia por documento para calcular usos");
        var copies = r.VerifyCopies(default);
        var group = copies.Groups.Single(g => g.Length == 6);
        check(group.Copies.Length == 3 && group.ReviewBytes == 6 && group.Copies.Single(c => c.Review).Path == p("art/c.xyz"),"conservar ambas copias vinculadas y excluir distinto contenido del mismo tamaño");
        check(copies.Groups.All(g => g.Length > 0), "no se cuentan archivos vacíos");
        if (hard) check(copies.Skipped.Contains(p("alias")) && copies.Skipped.Contains(p("old2")) && copies.Groups.Count == 1,
            "los enlaces físicos no cuentan como espacio para revisar");
        Fails<OperationCanceledException>(() => r.VerifyCopies(new(true)),"cancelación de duplicados");
        check(r.Compare(Scan(),default).Files.Count == 0, "sin cambios en el mismo árbol");
        var plan = PackPlan.Build(r,[p("main.md"),p("main.md"),p("key.pem")]);
        check(plan.Items.Select(i => i.Relative).ToHashSet().SetEquals(["main.md","style.css","other.css",@"art\a.bin"]), "ZIP transitivo, sin duplicar ciclos y sin claves");
        check(plan.Missing == 1 && plan.ExcludedCount == 2 && plan.Outside == 1, "ZIP avisa de ausentes, excluidos y externos");
        var originals = r.Inventory.Keys.ToDictionary(k => k,Hash);
        string output = Path.Combine(test,"Ejemplo.zip");
        plan.Save(output);
        using (var zip = ZipFile.OpenRead(output))
        {
            check(zip.Entries.Count == 4 && zip.GetEntry("art/a.bin") != null, "entradas relativas portables en ZIP");
            check(zip.Entries.All(e =>
            {
                using var input = e.Open();
                return Hash(p(e.FullName)) == Convert.ToHexString(SHA256.HashData(input));
            }), "contenido del ZIP idéntico a los originales");
        }
        var stamp = Hash(output);
        Fails<IOException>(() => plan.Save(output), "no sobrescribir ZIP existente");
        check(Hash(output) == stamp && originals.All(k => Hash(k.Key) == k.Value), "se preservan el destino y los originales");
        string partial = Path.Combine(test,"sin-publicar.zip");
        using var cancel = new CancellationTokenSource();
        Fails<OperationCanceledException>(() => plan.Save(partial,cancel.Token,new CancelOnWrite(cancel)),"cancelar ZIP durante escritura");
        check(!File.Exists(partial) && !Directory.EnumerateFiles(test,"*.tmp").Any(), "limpieza del ZIP temporal tras cancelación");
        var unsafeFile = new FileInfo(Path.Combine(test,"outside.dat"));
        var unsafePlan = new PackPlan(root,[new(new(unsafeFile.FullName,unsafeFile.Length,unsafeFile.LastWriteTimeUtc.Ticks,""),"outside.dat",true)],0,0,0,0);
        Fails<ArgumentException>(() => unsafePlan.Save(partial),"no incluir rutas fuera del alcance");
        plan.Items.Single(i => i.Relative == "other.css").Include = false;
        plan.Save(partial);
        using (var zip = ZipFile.OpenRead(partial))
            check(zip.Entries.Count == 3 && zip.GetEntry("other.css") == null, "se respeta la selección manual del paquete");

        Write("art/a.bin","reemplazo");
        Write("missing.mp3","disponible");
        File.Move(p("art/b.bin"),p("art/nuevo.bin"));
        var after = Scan();
        var delta = after.Compare(r,default);
        check(delta.Files.Count == 4 && delta.Files.Count(c => c.Status == "Nuevo") == 2 &&
            delta.Files.Any(c => c.Status == "Modificado" && c.Before == 6) && delta.Files.Any(c => c.Status == "Ya no visible"), "altas, cambios y ausencias entre análisis");
        check(delta.NewBroken == 1 && delta.GoneBroken == 1,"cambios reales de destinos rotos aunque el total sea igual");
        Fails<InvalidOperationException>(() => after.Compare(Scanner.Run(p("main.md"),root,default),default), "no comparar selecciones distintas");
        check(r.VerifyCopies(default).Skipped.Contains(p("art/a.bin")), "la verificación descarta archivos modificados durante la sesión");
        string changed = Path.Combine(test,"modificado.zip");
        Fails<IOException>(() => plan.Save(changed), "se aborta el ZIP si un recurso cambió");
        check(!File.Exists(changed) && !Directory.EnumerateFiles(test,"*.tmp").Any(), "un fallo de lectura no publica el ZIP");
        Write("free1","sin usar");
        Write("free2","sin usar");
        var free = Scan().VerifyCopies(default).Groups.Single(g => g.Copies.Any(c => c.Path == p("free1")));
        check(free.Copies.Count(c => c.Review) == 1, "conservar siempre una copia sin referencias");
        Write("ignore.go","/*\n//go:embed phantom.png\n*/\n//go:embed *.png");
        Write("ignore.cs","// File.ReadAllBytes(\"phantom.png\")\nFile.OpenRead(name)");
        Write("ignore.dart","import 'package:unknown/app.dart';");
        Write("ignore.ps1","# . 'phantom.ps1'\nGet-Content \"$name/phantom.txt\"");
        check(!Scan().Edges.Any(e => Path.GetFileName(e.Source).StartsWith("ignore.")), "sin ejecutar scripts ni resolver comentarios, patrones o variables dinámicas");
        var data = new byte[2 * 1024 * 1024];
        File.WriteAllBytes(p("photo1.raw"),data);
        File.WriteAllBytes(p("photo2.raw"),data);
        data[800000] = 1;
        File.WriteAllBytes(p("photo3.raw"),data);
        data[0] = 1;
        File.WriteAllBytes(p("photo4.raw"),data);
        var large = Scan().VerifyCopies(default).Groups.Single(g => g.Length == data.Length);
        check(large.Copies.Select(c => Path.GetFileName(c.Path)).ToHashSet().SetEquals(["photo1.raw","photo2.raw"]),
              "los extremos iguales no bastan para declarar duplicados dos archivos grandes");
        check(Storage.Size(0) == "0 B" && Storage.Size(1024) == "1 KiB" && Storage.Size(1L << 40) == "1 TiB", "unidades binarias legibles");
    }
}

using System.Globalization;
using System.Text;
using System.IO;

static class PdfFixture
{
    public static void Create(string path)
    {
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 160] /Resources << >> /Annots [4 0 R 5 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [1 5 30 15] /A << /S /GoToR /F << /F (art/asset.png) >> /D [0 /Fit] >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [1 20 30 30] /A << /S /URI /URI (https://example.org/absent.png) >> >>"
        ];
        var sb = new StringBuilder("%PDF-1.5\n");
        var offsets = new List<int>();
        foreach (var obj in objects)
        {
            offsets.Add(sb.Length);
            sb.Append($"{offsets.Count} 0 obj\n{obj}\nendobj\n");
        }
        int start = sb.Length;
        sb.Append($"xref\n0 {offsets.Count+1}\n0000000000 65535 f \n");
        foreach (int pos in offsets) sb.Append(pos.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        sb.Append($"trailer\n<< /Size {offsets.Count+1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        File.WriteAllText(path,sb.ToString(),Encoding.ASCII);
    }
}

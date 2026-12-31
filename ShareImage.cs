using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CanIDelete;

// Project to counts before drawing. No user-supplied strings, filenames or raw paths enter the renderer.
public static class ShareImage
{
    readonly record struct Counts(bool Audit, int Files, int ReferencedBy, int Indirect, int Broken, int Warnings,
        int Read, int Partial, int Skipped, int Failed, int Unlinked);
    public static void Save(string path, Report r)
    {
        var bitmap = Draw(new Counts(r.IsAudit, r.Parsed + r.Unsupported + r.Failed,
            r.SourceCount, r.Indirect.Count, r.Broken.Count, r.Warnings.Count,
            r.Parsed - r.Partial, r.Partial, r.Unsupported, r.Failed, r.Unlinked));
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        png.Save(stream);
    }
    static RenderTargetBitmap Draw(Counts v)
    {
        var visual = new DrawingVisual();
        static Brush B(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        const string white = "#FFFFFF", blue = "#7DB3FF", muted = "#BDCCE4", accent = "#F6B960";
        using (var d = visual.RenderOpen())
        {
            void Text(string text, double x, double y, double size, string color, bool bold = false)
            {
                var face = new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold ? FontWeights.SemiBold : FontWeights.Normal,FontStretches.Normal);
                d.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,face,size,B(color),1),new Point(x,y));
            }
            void Line(double y) => d.DrawLine(new Pen(B("#34465F"),1),new Point(64,y),new Point(1136,y));
            d.DrawRectangle(B("#101E34"),null,new Rect(0,0,1200,675));
            d.DrawGeometry(B(blue),null,Geometry.Parse("M82,46 L100,53 L99,67 Q97,79 82,87 Q68,79 66,67 L65,53 Z"));
            d.DrawGeometry(null,new Pen(B("#101E34"),4),Geometry.Parse("M73,64 L80,71 L92,59"));
            Text("CanIDelete",114,43,30,white,true);
            Text(v.Audit ? "Revisión de proyecto" : "Análisis de referencias",873,50,23,muted);
            Line(116);
            Text((v.Audit ? v.Files : v.ReferencedBy).ToString("N0"),62,133,96,white,true);
            Text(v.Audit ? "archivos en el proyecto" : v.ReferencedBy == 1 ? "archivo con enlace directo" : "archivos con enlace directo",67,258,32,white,true);
            string sub = v.Audit ? $"Sin referencias internas: {v.Unlinked:N0}" : $"Dependencias indirectas: {v.Indirect:N0}";
            Text(sub,68,316,23,muted);
            Text($"Enlaces rotos en el análisis: {v.Broken:N0}     ·     Avisos: {v.Warnings:N0}",68,358,23,v.Broken + v.Warnings > 0 ? accent : muted);
            var wire = new Pen(B("#6085BF"),3);
            int symbols = Math.Min(v.Audit ? v.Files : v.ReferencedBy, 6);
            for (int i = 0; i < symbols; i++)
            {
                int y = symbols == 1 ? 264 : 151 + 226 * i / (symbols - 1);
                d.DrawGeometry(null,wire,Geometry.Parse($"M802,{y} C900,{y} 890,264 981,264"));
                d.DrawRoundedRectangle(B("#243B5D"),wire,new Rect(735,y-17,72,34),9,9);
                d.DrawLine(new Pen(B(blue),4),new Point(752,y-5),new Point(788,y-5));
                d.DrawLine(new Pen(B(blue),4),new Point(752,y+6),new Point(778,y+6));
            }
            d.DrawRoundedRectangle(B("#326CD9"),null,new Rect(979,212,108,104),22,22);
            d.DrawGeometry(B(white),null,Geometry.Parse("M1010,235 H1040 L1056,251 V293 H1010Z"));
            d.DrawGeometry(B("#ADC9FB"),null,Geometry.Parse("M1040,235 V251 H1056Z"));
            int total = v.Audit ? v.Files : v.ReferencedBy;
            if (total > symbols) Text($"+{total - symbols:N0}",830,359,19,muted);
            Line(421);
            Text($"Cobertura de {v.Files:N0} archivos",66,444,25,white,true);
            int[] values = [v.Read,v.Partial,v.Skipped,v.Failed];
            string[] colors = [blue,accent,"#8B9EBE","#F47A7A"];
            string[] names = ["Leídos","Parciales","Sin lector","Con error"];
            double left = 67;
            for (int i = 0; i < 4; i++)
            {
                double w = values[i] * 1066d / Math.Max(1,v.Files);
                d.DrawRectangle(B(colors[i]),null,new Rect(left,501,w,13));
                left += w;
                int x = 74 + i * 265;
                d.DrawEllipse(B(colors[i]),null,new Point(x,555),6,6);
                Text($"{names[i]}  {values[i]:N0}",x+17,539,21,muted);
            }
            Text("Solo se comprueban las rutas compatibles. No encontrar enlaces no garantiza que sea seguro borrar.",67,609,20,muted);
        }
        var result = new RenderTargetBitmap(1200,675,96,96,PixelFormats.Pbgra32);
        result.Render(visual);
        return result;
    }
}

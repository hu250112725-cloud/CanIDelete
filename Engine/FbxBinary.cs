using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace CanIDelete;

// Seek over geometry, keyframes and embedded payloads without decoding them.
// Layout: https://code.blender.org/2013/08/fbx-binary-file-format-specification/
internal static class FbxBinary
{
    private static readonly UTF8Encoding Utf8 = new(false,true);
    private readonly record struct Node(string Name,long End,long Children);

    public static List<string>? TryRead(string path,CancellationToken token)
    {
        using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        using var reader = new BinaryReader(stream,Utf8);
        if (!reader.ReadBytes(23).AsSpan().SequenceEqual("Kaydara FBX Binary  \0\x1a\0"u8)) return null;
        int version = reader.ReadInt32();
        if (version < 6000 || version >= 8000) throw new InvalidDataException("Versión binaria FBX no reconocida.");
        bool wide = version >= 7500;
        int header = wide ? 25 : 13;
        int budget = 500000;
        long Size() => wide ? reader.ReadInt64() : reader.ReadUInt32();
        IEnumerable<Node> Siblings(long limit)
        {
            while (stream.Position + header <= limit)
            {
                token.ThrowIfCancellationRequested();
                if (--budget < 0) throw new InvalidDataException("Demasiados nodos FBX.");
                long end = Size(), count = Size(), bytes = Size();
                int nameLength = reader.ReadByte();
                if (end == 0) yield break;
                if (end > limit || end < stream.Position + nameLength || count < 0 || bytes < 0 ||
                    bytes > end-stream.Position-nameLength) throw new InvalidDataException("Longitud de nodo FBX inválida.");
                string name = Utf8.GetString(reader.ReadBytes(nameLength));
                yield return new Node(name,end,stream.Position+bytes);
                stream.Position = end;
            }
        }

        var external = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var embedded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in Siblings(stream.Length))
        {
            if (root.Name != "Objects") continue;
            stream.Position = root.Children;
            foreach (var obj in Siblings(root.End))
            {
                if (obj.Name is not ("Texture" or "Video")) continue;
                stream.Position = obj.Children;
                bool packed = false;
                string? relative = null, absolute = null;
                foreach (var field in Siblings(obj.End))
                {
                    if (field.Name is not ("Filename" or "FileName" or "RelativeFilename" or "RelativeFileName" or "Content")
                        || field.Children - stream.Position < 5) continue;
                    byte kind = reader.ReadByte();
                    if (kind != 'S' && kind != 'R') continue;
                    int n = reader.ReadInt32();
                    if (n < 0 || n > field.Children - stream.Position) throw new InvalidDataException("Propiedad de FBX incompleta.");
                    if (field.Name == "Content") { packed |= n > 0; continue; }
                    if (n == 0 || n > 32767) continue;
                    string value = Utf8.GetString(reader.ReadBytes(n)).TrimEnd('\0').Replace('\\','/');
                    if (field.Name.StartsWith("Relative",StringComparison.Ordinal)) relative = value;
                    else absolute = value;
                }
                if (packed)
                {
                    if (absolute != null) embedded.Add(absolute);
                    if (relative != null) embedded.Add(relative);
                }
                else if ((relative ?? absolute) is string file && StructuredReaders.Local(file) is string link) external.Add(link);
                if (external.Count+embedded.Count > 20000) throw new InvalidDataException("Demasiadas texturas FBX.");
            }
        }
        external.ExceptWith(embedded);
        return [..external];
    }
}

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using LibTessDotNet;

namespace ProjectZ.VectorText;

/// <summary>Project-Z vector font curves and metrics without a system font or bitmap atlas.</summary>
public sealed class CompiledFont
{
    public const string FamilyName = "ProjectZ Sans";
    private const int MaximumFaceBytes = 32 * 1024 * 1024;
    private static readonly Lazy<CompiledFont[]> Faces = new(ReadFaces);
    private static readonly Lazy<CompiledFont> RobotoThin = new(() => ReadEmbeddedMap("RobotoThin"));
    private static readonly Lazy<CompiledFont> RobotoLight = new(() => ReadEmbeddedMap("RobotoLight"));
    public static CompiledFont ForWeight(int weight) => Faces.Value[weight >= 650 ? 2 : weight >= 550 ? 1 : 0];
    public static CompiledFont ForRobotoWeight(int weight) => (weight >= 200 ? RobotoLight : RobotoThin).Value;
    private readonly float units, ascent;
    private readonly Glyph[] glyphs;
    private readonly Dictionary<int, ushort> characters;
    private readonly Kerning[] kerning;
    private readonly ConcurrentDictionary<ushort, Vector2[][]> contours = new();
    private readonly ConcurrentDictionary<ushort, float[]> triangles = new();
    public float LineHeight { get; }
    public int GlyphCount => glyphs.Length;

    private sealed class Glyph
    {
        internal ushort Advance;
        internal readonly List<(byte Kind, Vector2[] Points)> Commands = new();
    }
    private sealed class Kerning
    {
        internal readonly Dictionary<uint, short> Pairs = new();
        internal HashSet<ushort>? Coverage;
        internal ushort[] First = Array.Empty<ushort>(), Second = Array.Empty<ushort>();
        internal short[] Values = Array.Empty<short>();
        internal int Columns;
        internal bool TryGet(ushort a, ushort b, out short adjustment)
        {
            if (Coverage is null) return Pairs.TryGetValue(((uint)a << 16) | b, out adjustment);
            adjustment = 0;
            if (!Coverage.Contains(a)) return false;
            adjustment = Values[First[a] * Columns + Second[b]];
            return true;
        }
    }

    private CompiledFont(BinaryReader reader)
    {
        units = reader.ReadUInt16(); ascent = reader.ReadInt16();
        var descent = reader.ReadInt16(); var gap = reader.ReadInt16();
        if (units == 0 || ascent - descent + gap <= 0) throw new InvalidDataException("Invalid font metrics.");
        LineHeight = (ascent - descent + gap) / units;
        int glyphCount = ReadCount(reader, reader.ReadUInt16(), 4);
        if (glyphCount == 0) throw new InvalidDataException("A font map must contain at least one glyph.");
        glyphs = new Glyph[glyphCount];
        for (int i = 0; i < glyphs.Length; i++)
        {
            var glyph = glyphs[i] = new Glyph { Advance = reader.ReadUInt16() };
            int count = ReadCount(reader, reader.ReadUInt16(), 1);
            for (int c = 0; c < count; c++)
            {
                byte kind = reader.ReadByte();
                if (kind > 4) throw new InvalidDataException("Unknown vector outline command.");
                int length = kind == 4 ? 0 : kind == 2 ? 3 : kind == 3 ? 2 : 1;
                var points = new Vector2[length];
                for (int p = 0; p < length; p++)
                {
                    float x = reader.ReadSingle(), y = reader.ReadSingle();
                    if (!float.IsFinite(x) || !float.IsFinite(y) || Math.Abs(x) > 1_000_000 || Math.Abs(y) > 1_000_000)
                        throw new InvalidDataException("Invalid vector outline coordinate.");
                    points[p] = new Vector2(x, y);
                }
                glyph.Commands.Add((kind, points));
            }
        }
        int charactersCount = ReadCount(reader, reader.ReadUInt32(), 6);
        if (charactersCount > 0x110000) throw new InvalidDataException("Invalid Unicode map size.");
        characters = new Dictionary<int, ushort>(charactersCount);
        for (int i = 0; i < charactersCount; i++)
        {
            uint codepoint = reader.ReadUInt32();
            ushort glyph = ReadGlyphId(reader);
            if (codepoint > 0x10ffff || !characters.TryAdd((int)codepoint, glyph))
                throw new InvalidDataException("Invalid or duplicate Unicode mapping.");
        }
        kerning = new Kerning[ReadCount(reader, reader.ReadUInt16(), 1)];
        for (int k = 0; k < kerning.Length; k++)
        {
            var table = kerning[k] = new Kerning();
            byte kind = reader.ReadByte();
            if (kind == 1)
            {
                int count = ReadCount(reader, reader.ReadUInt32(), 6);
                for (int i = 0; i < count; i++)
                {
                    uint a = ReadGlyphId(reader), b = ReadGlyphId(reader);
                    if (!table.Pairs.TryAdd((a << 16) | b, reader.ReadInt16()))
                        throw new InvalidDataException("Duplicate kerning pair.");
                }
            }
            else if (kind == 2)
            {
                int count = ReadCount(reader, reader.ReadUInt16(), 2);
                table.Coverage = new HashSet<ushort>();
                for (int i = 0; i < count; i++) table.Coverage.Add(ReadGlyphId(reader));
                table.First = new ushort[glyphs.Length]; table.Second = new ushort[glyphs.Length];
                for (int i = 0; i < glyphs.Length; i++) table.First[i] = reader.ReadUInt16();
                for (int i = 0; i < glyphs.Length; i++) table.Second[i] = reader.ReadUInt16();
                int rows = reader.ReadUInt16(); table.Columns = reader.ReadUInt16();
                if (table.First.Any(x => x >= rows) || table.Second.Any(x => x >= table.Columns))
                    throw new InvalidDataException("Invalid kerning class index.");
                int size = ReadCount(reader, (uint)rows * (uint)table.Columns, 2);
                table.Values = new short[size];
                for (int i = 0; i < table.Values.Length; i++) table.Values[i] = reader.ReadInt16();
            }
            else throw new InvalidDataException("Unknown vector font kerning table.");
        }
    }

    private ushort ReadGlyphId(BinaryReader reader)
    {
        ushort id = reader.ReadUInt16();
        return id < glyphs.Length ? id : throw new InvalidDataException("Invalid glyph index.");
    }

    private static int ReadCount(BinaryReader reader, uint count, int minimumRecordBytes)
    {
        if (count > (reader.BaseStream.Length - reader.BaseStream.Position) / minimumRecordBytes)
            throw new InvalidDataException("Invalid vector font record count.");
        return (int)count;
    }

    /// <summary>Loads a single-face Project-Z PZV1 map from a gzip-compressed stream.</summary>
    public static CompiledFont LoadMap(Stream stream)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        using var zip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new BinaryReader(zip);
        ReadHeader(reader);
        var face = ReadFace(reader);
        if (zip.ReadByte() != -1) throw new InvalidDataException("Expected a single-face Project-Z font map.");
        return face;
    }

    private static CompiledFont ReadEmbeddedMap(string name)
    {
        using var source = typeof(CompiledFont).Assembly.GetManifestResourceStream($"ProjectZ.VectorText.{name}.pzfont")
            ?? throw new InvalidOperationException($"Bundled font {name} is missing.");
        return LoadMap(source);
    }

    private static void ReadHeader(BinaryReader reader)
    {
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "PZV1")
            throw new InvalidDataException("Invalid Project-Z vector font header.");
    }

    private static CompiledFont ReadFace(BinaryReader reader)
    {
        uint length = reader.ReadUInt32();
        if (length is < 10 or > MaximumFaceBytes) throw new InvalidDataException("Unsupported vector font size.");
        var data = reader.ReadBytes((int)length);
        if (data.Length != length) throw new InvalidDataException("Truncated vector font map.");
        using var face = new BinaryReader(new MemoryStream(data, writable: false));
        var result = new CompiledFont(face);
        if (face.BaseStream.Position != length) throw new InvalidDataException("Invalid vector font map length.");
        return result;
    }

    private static CompiledFont[] ReadFaces()
    {
        using var input = new MemoryStream(Convert.FromBase64String(string.Concat(OutlineData.Chunks)));
        using var zip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new BinaryReader(zip);
        ReadHeader(reader);
        var faces = new CompiledFont[3];
        for (int i = 0; i < faces.Length; i++) faces[i] = ReadFace(reader);
        return faces;
    }

    public bool SupportsText(string text)
    {
        foreach (var cp in Codepoints(NormalizeText(text)))
        {
            if (cp is 9 or 10 or 13) continue;
            // Complex scripts retain the host's shaping and fallback instead of drawing isolated glyphs.
            if ((cp >= 0x590 && cp <= 0x1CFF) || (cp >= 0x300 && cp <= 0x36F) || !characters.ContainsKey(cp)) return false;
        }
        return true;
    }

    public Vector2 Measure(string text, float emSize, bool pixelPerfect = false) => Layout(text, emSize, pixelPerfect, null);

    /// <summary>Returns laid-out, closed path contours in screen coordinates, preserving their winding.</summary>
    public Vector2[][] GetContours(string text, float emSize, bool pixelPerfect = false)
    {
        var result = new List<Vector2[]>();
        float scale = emSize / units;
        Layout(text, emSize, pixelPerfect, (id, x, y) =>
        {
            foreach (var contour in contours.GetOrAdd(id, FlattenContours))
            {
                var placed = new Vector2[contour.Length];
                for (int i = 0; i < placed.Length; i++)
                    placed[i] = new Vector2(x + contour[i].X * scale, y + (ascent - contour[i].Y) * scale);
                result.Add(placed);
            }
        });
        return result.ToArray();
    }

    public float[] GetTriangles(string text, float emSize, bool pixelPerfect = false)
    {
        var result = new List<float>();
        Layout(text, emSize, pixelPerfect, (id, x, y) =>
        {
            var mesh = triangles.GetOrAdd(id, Tessellate);
            for (int i = 0; i < mesh.Length; i += 2)
            {
                result.Add(x + mesh[i] * emSize / units);
                result.Add(y + (ascent - mesh[i + 1]) * emSize / units);
            }
        });
        return result.ToArray();
    }

    private Vector2 Layout(string text, float size, bool pixelPerfect, Action<ushort, float, float>? emit)
    {
        if (float.IsNaN(size) || float.IsInfinity(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (string.IsNullOrEmpty(text)) return Vector2.Zero;
        text = NormalizeText(text.Replace("\r\n", "\n").Replace('\r', '\n'));
        float x = 0, y = 0, width = 0, line = (float)Math.Ceiling(LineHeight * size);
        ushort previous = 0;
        foreach (int cp in Codepoints(text))
        {
            if (cp == '\n') { width = Math.Max(width, x); x = 0; y += line; previous = 0; continue; }
            if (cp == '\t')
            {
                float space = characters.TryGetValue(32, out var spaceId) ? glyphs[spaceId].Advance : units / 2;
                float tab = Math.Max(1, space) * size / units * 4;
                x = ((float)Math.Floor(x / tab) + 1) * tab; previous = 0; continue;
            }
            ushort id = characters.TryGetValue(cp, out var mapped) ? mapped : (ushort)0;
            foreach (var table in kerning)
                if (table.TryGet(previous, id, out var adjustment)) { x += adjustment * size / units; break; }
            if (pixelPerfect) x = (float)Math.Round(x, MidpointRounding.AwayFromZero);
            emit?.Invoke(id, x, y);
            x += glyphs[id].Advance * size / units;
            if (pixelPerfect) x = (float)Math.Round(x, MidpointRounding.AwayFromZero);
            previous = id;
        }
        return new Vector2(Math.Max(width, x), y + line);
    }

    /// <summary>Canonical text with unpaired UTF-16 code units replaced, including transient caret prefixes.</summary>
    public static string NormalizeText(string text)
    {
        // Caret/wrapping measurements can end between an emoji's UTF-16 pair.
        // Replace only unpaired code units before NFC, preserving valid pairs.
        char[]? repaired = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { i++; continue; }
            (repaired ??= text.ToCharArray())[i] = '\uFFFD';
        }
        return (repaired is null ? text : new string(repaired)).Normalize(NormalizationForm.FormC);
    }

    private static IEnumerable<int> Codepoints(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                yield return char.ConvertToUtf32(c, text[++i]);
            else yield return char.IsSurrogate(c) ? 0xFFFD : c;
        }
    }

    private Vector2[][] FlattenContours(ushort id)
    {
        var result = new List<Vector2[]>();
        var contour = new List<Vector2>();
        Vector2 current = default;
        void Close()
        {
            if (contour.Count >= 3) result.Add(contour.ToArray());
            contour.Clear();
        }
        foreach (var command in glyphs[id].Commands)
        {
            var p = command.Points;
            switch (command.Kind)
            {
                case 0: Close(); contour.Add(current = p[0]); break;
                case 1: contour.Add(current = p[0]); break;
                case 2: Cubic(contour, current, p[0], p[1], p[2], 0); current = p[2]; break;
                case 3:
                    Cubic(contour, current, current + (p[0] - current) * (2f / 3), p[1] + (p[0] - p[1]) * (2f / 3), p[1], 0);
                    current = p[1]; break;
                case 4: Close(); break;
            }
        }
        Close();
        return result.ToArray();
    }

    private float[] Tessellate(ushort id)
    {
        var tess = new Tess();
        foreach (var contour in contours.GetOrAdd(id, FlattenContours))
            tess.AddContour(contour.Select(p => new ContourVertex { Position = new Vec3(p.X, p.Y, 0) }).ToArray());
        tess.Tessellate(WindingRule.NonZero, ElementType.Polygons, 3);
        var result = new List<float>();
        for (int i = 0; i < tess.ElementCount * 3; i += 3)
        {
            if (tess.Elements[i] < 0 || tess.Elements[i + 1] < 0 || tess.Elements[i + 2] < 0) continue;
            for (int j = 0; j < 3; j++)
            {
                var v = tess.Vertices[tess.Elements[i + j]].Position;
                result.Add(v.X); result.Add(v.Y);
            }
        }
        return result.ToArray();
    }

    private static void Cubic(List<Vector2> points, Vector2 a, Vector2 b, Vector2 c, Vector2 d, int depth)
    {
        // De Casteljau subdivision in design units: retains curves at large and fractional display scales.
        var ab = (a + b) / 2; var bc = (b + c) / 2; var cd = (c + d) / 2;
        var abc = (ab + bc) / 2; var bcd = (bc + cd) / 2; var midpoint = (abc + bcd) / 2;
        if (depth >= 12 || (Vector2.DistanceSquared(b, (2 * a + d) / 3) < .01f && Vector2.DistanceSquared(c, (a + 2 * d) / 3) < .01f))
        { points.Add(d); return; }
        Cubic(points, a, ab, abc, midpoint, depth + 1);
        Cubic(points, midpoint, bcd, cd, d, depth + 1);
    }
}

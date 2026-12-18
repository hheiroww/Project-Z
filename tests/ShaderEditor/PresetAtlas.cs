using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Xna.Framework.Graphics;
using ProjectZ;
using ProjectZ.ShaderEditor;
using ProjectZ.Shared.Drawing.UI.Primitives;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Point = Microsoft.Xna.Framework.Point;

/// <summary>Offline DX11 renderer. No editor windows or runtime compilation of the catalog.</summary>
internal static class PresetAtlas
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Type Atlas = typeof(Shaders).Assembly.GetType("ProjectZ.Windows.ShaderEditing.ShaderPresetThumbnails", true)!;
    static readonly ShaderPreset[] Catalog = [.. ShaderPresets.All, .. SurfaceMaterials.Presets];
    static readonly Point Size = (Point)Atlas.GetMethod("AtlasSize", Static)!.Invoke(null, [Catalog.Length])!;
    static Rectangle Bounds(int index) => (Rectangle)Atlas.GetMethod("TileBounds", Static)!.Invoke(null, [index])!;
    static readonly double Seconds = (double)Atlas.GetField("SampleTime", Static)!.GetRawConstantValue()!;
    static string Digest(string source) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.ReplaceLineEndings("\n"))));
    static string Fingerprint(ShaderPreset preset) => $"{preset.Id} {Digest(ShaderGenerator.Generate(preset.CreateDocument()))}";

    public static void Render(string output)
    {
        if (!Path.IsPathFullyQualified(output)) throw new ArgumentException("Supply the absolute destination for the generated images.");
        Directory.CreateDirectory(output);
        var compiler = Path.Combine(AppContext.BaseDirectory, "ProjectZ.ShaderCompiler");
        var stage = Environment.GetEnvironmentVariable("PROJECTZ_PRESET_TEST_STAGE");
        if (string.IsNullOrWhiteSpace(stage) || !Path.IsPathFullyQualified(stage)) throw new ArgumentException("PROJECTZ_PRESET_TEST_STAGE must name an absolute directory.");
        var tile = Bounds(0);
        int width = tile.Width * 2, height = tile.Height * 2;
        using var owner = new System.Windows.Forms.Form();
        using var device = new GraphicsDevice(GraphicsAdapter.DefaultAdapter, GraphicsProfile.HiDef,
            new PresentationParameters { DeviceWindowHandle = owner.Handle, BackBufferWidth = width, BackBufferHeight = height,
                BackBufferFormat = SurfaceFormat.Color, DepthStencilFormat = DepthFormat.Depth24Stencil8, PresentationInterval = PresentInterval.Immediate });
        using var batch = new SpriteBatch(device);
        using var demo = new Texture2D(device, width, height);
        var sample = Atlas.GetMethod("SamplePixels", Static)!;
        demo.SetData((Color[])sample.Invoke(null, [width, height, false])!);
        var checker = (Color[])sample.Invoke(null, [width, height, true])!;
        var pixels = new Color[Size.X * Size.Y];
        var render = typeof(XamlNativeEffect).GetMethod("Render", Instance)!;
        var clock = typeof(XamlNativeEffect).GetProperty("TimeOverride", Instance)!;
        var shaders = new byte[Catalog.Length][];
        Parallel.For(0, Catalog.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
        {
            var graph = Catalog[i].CreateDocument();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var result = ShaderCompiler.CompileAsync(ShaderGenerator.Generate(graph), ShaderBackend.DirectX11,
                compiler, Path.Combine(stage, Catalog[i].Id), deadline.Token).GetAwaiter().GetResult();
            if (!result.Success) throw new InvalidOperationException($"{Catalog[i].Name} failed compilation. {result.Diagnostics}");
            shaders[i] = result.Bytecode!;
        });
        for (int i = 0; i < Catalog.Length; ++i)
        {
            var preset = Catalog[i];
            Console.WriteLine($"Rendering {i+1}/{Catalog.Length} {preset.Name}");
            using var effect = XamlNativeEffect.FromCompiledShader(shaders[i]);
            var graph = preset.CreateDocument();
            effect.ShaderGraphJson = graph.ToJson();
            if (ShaderGenerator.UsesAudio(graph))
            {
                effect.AudioFrame = ShaderAudioFrame.CreateDemo(Seconds);
                effect.AudioSampler = t => ShaderAudioFrame.CreateDemo(t).Values;
            }
            Color[] Frame(float time)
            {
                clock.SetValue(effect, time);
                var source = (Texture2D)render.Invoke(effect, [device, width, height, (Action)(() =>
                {
                    batch.Begin(blendState: BlendState.Opaque);
                    batch.Draw(demo, new Rectangle(0, 0, width, height), Color.White);
                    batch.End();
                }), null])!;
                device.SetRenderTarget(null);
                var frame = new Color[width * height];
                source.GetData(frame);
                return frame;
            }
            var rendered = Frame((float)Seconds);
            if (ShaderPresets.IsGenerator(preset)) CheckLoop(preset, graph, effect, Frame);
            var bounds = Bounds(i);
            for (int y = -1; y <= tile.Height; ++y)
            for (int x = -1; x <= tile.Width; ++x)
            {
                // Supersample and flatten premultiplied transparency over the preview checker.
                int index = 2 * (Math.Clamp(y, 0, tile.Height - 1) * width + Math.Clamp(x, 0, tile.Width - 1));
                var rgba = (rendered[index].ToVector4() + rendered[index + 1].ToVector4() +
                    rendered[index + width].ToVector4() + rendered[index + width + 1].ToVector4()) * 0.25f;
                pixels[(bounds.Y + y) * Size.X + bounds.X + x] = new Color(rgba + checker[index].ToVector4() * (1 - rgba.W));
            }
        }
        using var image = new Texture2D(device, Size.X, Size.Y);
        image.SetData(pixels);
        using (var png = File.Create(Path.Combine(output, "PresetAtlas.png")))
            image.SaveAsPng(png, Size.X, Size.Y);
        File.WriteAllLines(Path.Combine(output, "PresetAtlas.txt"), Catalog.Select(Fingerprint));
    }

    // Hold the audio constant so changes in the soundtrack cannot hide a frozen
    // generator or introduce a false discontinuity at the end of its cycle.
    static void CheckLoop(ShaderPreset preset, ShaderDocument graph, XamlNativeEffect effect, Func<float, Color[]> frame)
    {
        var controls = ShaderGenerator.GetVideoAutomationParameters(graph);
        float Default(string name) => (float)controls.Single(p => p.Name == name).DefaultValue;
        float duration = Default("LoopSeconds") / Default("Speed");
        if (!float.IsFinite(duration) || duration <= 0) throw new InvalidDataException($"Invalid loop duration for {preset.Name}.");

        Color[] CheckSignal(ShaderAudioFrame signal)
        {
            effect.AudioFrame = signal;
            effect.AudioSampler = _ => signal.Values;
            var first = frame(0);
            var interior = frame(duration * .31f);
            if (!first.AsSpan().SequenceEqual(frame(duration)))
                throw new InvalidDataException($"Loop endpoints differ for {preset.Name}.");
            if (first.AsSpan().SequenceEqual(interior))
                throw new InvalidDataException($"No motion in {preset.Name}.");
            return interior;
        }

        var quiet = CheckSignal(new ShaderAudioFrame());
        var music = CheckSignal(ShaderAudioFrame.CreateDemo(1.375));
        if (quiet.AsSpan().SequenceEqual(music))
            throw new InvalidDataException($"No audio response in {preset.Name}.");
        Console.WriteLine($"PASS {preset.Name} loops at {duration}s with fixed audio and silence, moves and reacts to audio.");
    }

    public static void Check()
    {
        const string prefix = "ProjectZ.ShaderEditing.PresetAtlas.";
        var assembly = typeof(Shaders).Assembly;
        using var manifest = new StreamReader(assembly.GetManifestResourceStream(prefix + "txt")!);
        using var stream = assembly.GetManifestResourceStream(prefix + "png")!;
        using var image = new System.Drawing.Bitmap(stream);
        if (image.Width != Size.X || image.Height != Size.Y) throw new InvalidDataException("Atlas dimensions do not fit this release.");
        var unique = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Catalog.Length; ++i)
        {
            var preset = Catalog[i];
            if (manifest.ReadLine() != Fingerprint(preset)) throw new InvalidDataException($"Refresh rendered atlas for {preset.Name}.");
            var r = Bounds(i);
            var pixels = new int[r.Width * r.Height];
            for (int y = 0; y < r.Height; ++y)
            {
                for (int x = 0; x < r.Width; ++x)
                    pixels[y * r.Width + x] = image.GetPixel(r.Left + x, r.Top + y).ToArgb();
                if (pixels[y * r.Width] != image.GetPixel(r.Left - 1, r.Top + y).ToArgb() ||
                    pixels[y * r.Width + r.Width - 1] != image.GetPixel(r.Right, r.Top + y).ToArgb())
                    throw new InvalidDataException($"Texture bleed in {preset.Name}.");
            }
            var hash = SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
            if (pixels.Distinct().Count() < 12 || !unique.Add(Convert.ToHexString(hash)))
                throw new InvalidDataException($"{preset.Name} has a blank or duplicate render.");
        }
        using var layout = assembly.GetManifestResourceStream("ProjectZ.ShaderEditing.ShaderEditorWindow.xaml")!;
        var markup = System.Xml.Linq.XDocument.Load(layout);
        foreach (var key in new[] { "PresetResults", "PresetPreview", "PresetFavorite", "PresetPlay", "PresetFull", "LiveApply" })
            if (!markup.Descendants().Any(element => element.Attributes().Any(a => a.Value == key)))
                throw new InvalidDataException($"The editor is missing {key}.");
        Console.WriteLine($"PASS {Catalog.Length} unique rendered shader thumbnails match their graph fingerprints.");
    }
}

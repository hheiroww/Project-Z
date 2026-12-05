using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace ProjectZ.StudioScenes;

internal sealed class TerrainMaterialAssets(string? sceneDirectory, string? materialDirectory)
{
    private const int CachedImageLimit = 34;
    private readonly Dictionary<(string Path, int Side), TerrainImage> _images = new();
    private readonly TerrainLayerMaps?[] _layers = new TerrainLayerMaps[5];
    private StudioTerrainReliefMap? _reliefSettings;
    private TerrainImage? _relief;
    private StudioTerrainMaterial? _preparedMaterial;
    private bool _higherResolution;

    internal bool HasLayers { get; private set; }

    internal void Invalidate()
    {
        _images.Clear();
        Array.Clear(_layers);
        _relief = null;
        _reliefSettings = null;
        _preparedMaterial = null;
        HasLayers = false;
    }

    internal void Prepare(StudioTerrain settings, bool higherResolution = false)
    {
        var material = settings.Material;
        if (_preparedMaterial == material && _reliefSettings == settings.ReliefMap && _higherResolution == higherResolution) return;
        if (_higherResolution != higherResolution)
        {
            _images.Clear();
            _higherResolution = higherResolution;
        }
        _preparedMaterial = null;
        HasLayers = false;
        Array.Clear(_layers);
        if (material.Enabled && material.TextureStrength > 0)
        {
            foreach (var layer in Enum.GetValues<StudioTerrainTextureLayer>())
            {
                if (layer == StudioTerrainTextureLayer.Snow && !material.SnowEnabled) continue;
                var authored = material.GetTextures(layer);
                var images = new TerrainImage?[6];
                foreach (var channel in Enum.GetValues<StudioTerrainTextureChannel>())
                {
                    var source = authored?.Get(channel) is { } custom ? ResolveCustom(custom) : FindPreset(material.TexturePreset, layer, channel);
                    if (source is not null)
                    {
                        var vectorMap = channel is StudioTerrainTextureChannel.BaseColor or StudioTerrainTextureChannel.Normal;
                        var side = vectorMap ? (higherResolution ? 1536 : 768) : (higherResolution ? 768 : 512);
                        images[(int)channel] = Load(source, side);
                    }
                }
                if (images.All(image => image is null)) continue;
                _layers[(int)layer] = new TerrainLayerMaps(images, authored?.TileSize ?? 1, authored?.InvertNormalGreen ?? false);
                HasLayers = true;
            }
        }
        _reliefSettings = settings.ReliefMap;
        _relief = settings.ReliefMap is { } relief ? Load(ResolveCustom(relief.Image), 1024) : null;
        _preparedMaterial = material with { };
    }

    internal TerrainLayerMaps? Layer(StudioTerrainTextureLayer layer) => _layers[(int)layer];

    internal float ReliefOffset(float x, float z)
    {
        if (_reliefSettings is not { } settings || _relief is not { } image) return 0;
        var uv = new Vector2((x - settings.CenterX) / settings.Width + .5f, (z - settings.CenterZ) / settings.Depth + .5f);
        if (uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1) return 0;
        var color = image.Sample(uv, clamp: true, alphaWeighted: true);
        var level = Vector3.Dot(new Vector3(color.X, color.Y, color.Z), new Vector3(.2126f, .7152f, .0722f));
        return (level - settings.ZeroLevel) * color.W * settings.Strength;
    }

    private string ResolveCustom(string path) => StudioSceneFile.ResolveTerrainTexture(sceneDirectory ??
        throw new InvalidDataException("This terrain references image files. Provide the original scene directory to the renderer."), path);

    private string? FindPreset(StudioTerrainTexturePreset preset, StudioTerrainTextureLayer layer, StudioTerrainTextureChannel channel)
    {
        if (preset == StudioTerrainTexturePreset.Procedural) return null;
        var layerName = layer.ToString().ToLowerInvariant();
        var fileName = channel switch
        {
            StudioTerrainTextureChannel.BaseColor => "base-color",
            StudioTerrainTextureChannel.AmbientOcclusion => "ao",
            _ => channel.ToString().ToLowerInvariant()
        };
        var pack = preset.ToString().ToLowerInvariant();
        return Find(materialDirectory, pack) ?? Find(materialDirectory, "default") ??
            Find(Path.Combine(AppContext.BaseDirectory, "TerrainMaterials"), pack) ??
            Find(Path.Combine(AppContext.BaseDirectory, "TerrainMaterials"), "default");

        string? Find(string? directory, string name)
        {
            if (directory is null) return null;
            foreach (var extension in StudioSceneFile.TerrainImageExtensions)
            {
                var relative = Path.Combine(name, layerName, fileName + extension);
                if (File.Exists(Path.Combine(directory, relative)))
                    return StudioSceneFile.ResolveTerrainTexture(directory, relative);
            }
            return null;
        }
    }

    private TerrainImage Load(string fullPath, int side)
    {
        var key = (fullPath, side);
        if (_images.TryGetValue(key, out var existing)) return existing;
        if (_images.Count >= CachedImageLimit) _images.Clear();
        var image = TerrainImage.Load(fullPath, side);
        _images.Add(key, image);
        return image;
    }
}

internal sealed record TerrainLayerMaps(TerrainImage?[] Maps, float TileSize, bool InvertNormalGreen);

internal sealed class TerrainImage(int width, int height, int[] pixels)
{
    internal static TerrainImage Load(string path, int workingSide)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 512L * 1024 * 1024)
            throw new InvalidDataException("A terrain texture exceeds the 512 MiB input limit.");
        using var source = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
        if (source.Width is < 2 or > 8192 || source.Height is < 2 or > 8192)
            throw new InvalidDataException("Terrain textures must measure 2 to 8192 pixels per side.");
        var ratio = Math.Min(1f, (float)workingSide / Math.Max(source.Width, source.Height));
        var width = Math.Max(2, (int)Math.Round(source.Width * ratio));
        var height = Math.Max(2, (int)Math.Round(source.Height * ratio));
        using var proxy = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(proxy))
        using (var attributes = new ImageAttributes())
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            graphics.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        }
        var pixels = new int[checked(width * height)];
        var data = proxy.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var row = 0; row < height; row++)
                Marshal.Copy(data.Scan0 + row * data.Stride, pixels, row * width, width);
        }
        finally { proxy.UnlockBits(data); }
        return new TerrainImage(width, height, pixels);
    }

    internal Vector4 Sample(Vector2 uv, bool clamp = false, bool alphaWeighted = false)
    {
        var x = Coordinate(uv.X, width, clamp);
        var y = Coordinate(uv.Y, height, clamp);
        var left = (int)MathF.Floor(x);
        var top = (int)MathF.Floor(y);
        var right = Index(left + 1, width, clamp);
        var bottom = Index(top + 1, height, clamp);
        var dx = x - left;
        var dy = y - top;
        left = Index(left, width, clamp);
        top = Index(top, height, clamp);
        var upperLeft = StudioColor.Decode(pixels[top * width + left]);
        var upperRight = StudioColor.Decode(pixels[top * width + right]);
        var lowerLeft = StudioColor.Decode(pixels[bottom * width + left]);
        var lowerRight = StudioColor.Decode(pixels[bottom * width + right]);
        if (alphaWeighted)
        {
            upperLeft = Premultiply(upperLeft);
            upperRight = Premultiply(upperRight);
            lowerLeft = Premultiply(lowerLeft);
            lowerRight = Premultiply(lowerRight);
        }
        var color = Vector4.Lerp(Vector4.Lerp(upperLeft, upperRight, dx), Vector4.Lerp(lowerLeft, lowerRight, dx), dy);
        return alphaWeighted && color.W > 0 ? new Vector4(color.X / color.W, color.Y / color.W, color.Z / color.W, color.W) : color;
    }

    private static Vector4 Premultiply(Vector4 color) => new(color.X * color.W, color.Y * color.W, color.Z * color.W, color.W);

    private static float Coordinate(float value, int size, bool clamp) => clamp
        ? Math.Clamp(value, 0, 1) * (size - 1)
        : (value - MathF.Floor(value)) * size - .5f;

    private static int Index(int value, int size, bool clamp) => clamp
        ? Math.Clamp(value, 0, size - 1)
        : (value + size) % size;
}

using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using ProjectZ.StudioScenes;

internal static class TerrainMaterialSmoke
{
    internal static void Run(string fixture)
    {
        Directory.CreateDirectory(fixture);
        CheckBrush();
        Write("base-color", 8192, 16, Color.DarkKhaki, Color.Brown);
        Write("normal", 32, 32, Color.FromArgb(225, 128, 208), Color.FromArgb(72, 176, 224));
        Write("roughness", 32, 32, Color.White, Color.DarkGray);
        Write("metallic", 32, 32, Color.Gray, Color.Black);
        Write("ao", 32, 32, Color.Black, Color.White);
        Write("height", 32, 32, Color.White, Color.Black);
        using (var relief = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
        {
            using (var graphics = Graphics.FromImage(relief))
            {
                graphics.Clear(Color.Transparent);
                graphics.FillRectangle(Brushes.White, 12, 12, 8, 8);
            }
            relief.Save(Path.Combine(fixture, "relief.png"), ImageFormat.Png);
        }

        var scene = new StudioScene
        {
            Terrain = new StudioTerrain
            {
                Endless = true, ShowWater = false, Grid = 65, Seed = 917,
                Material = new StudioTerrainMaterial
                {
                    TexturePreset = StudioTerrainTexturePreset.Procedural, TextureResolution = 128, Detail = new(),
                    GrassTextures = new StudioTerrainTextureSet
                    {
                        BaseColor = "base-color.png", Normal = "normal.png", Roughness = "roughness.png",
                        Metallic = "metallic.png", AmbientOcclusion = "ao.png", Height = "height.png", TileSize = .64f
                    }
                },
                Foliage = new StudioTerrainFoliage { TreeDensity = .96f, GrassCoverage = .72f, RockDensity = .9f },
                ReliefMap = new StudioTerrainReliefMap { Image = "relief.png", Width = 3, Depth = 3, Strength = .6f }
            }
        };
        var manifest = Path.Combine(fixture, "landscape.pzscene3d");
        StudioSceneFile.Save(manifest, scene);
        Require(StudioSceneFile.Load(manifest) == scene, "Landscape settings, relative map paths and alpha-relief settings round-trip.");
        var assets = new TerrainMaterialAssets(fixture, null);
        assets.Prepare(scene.Terrain);
        Require(assets.HasLayers && assets.ReliefOffset(0, 0) > .25f && Math.Abs(assets.ReliefOffset(1.2f, 1.2f)) < .0001f,
            "The 8192-pixel albedo and all PBR maps are readable, and painted relief follows image alpha.");
        Require(Enumerable.Range(0, 100).All(index => assets.ReliefOffset(index * .0075f, 0) >= 0),
            "Filtering white painted relief into transparent pixels must not create a negative halo.");
        var indices = TerrainGeometry.CreateIndices(TerrainGeometry.LandGrid(scene.Terrain));
        TerrainGeometry Build(TerrainRegion region) => new(scene.Terrain, region, indices, [], 0, assets);
        var left = Build(new TerrainRegion(-2, 2, 2));
        var right = Build(new TerrainRegion(2, 2, 2));
        var again = Build(left.Region);
        Require(left.BakedLighting && left.Foliage.Length is > 0 and <= 6500 && left.Foliage.SequenceEqual(again.Foliage) &&
            left.FoliageIndices.SequenceEqual(again.FoliageIndices),
            $"Seeded foliage is repeatable and bounded per terrain chunk. Generated {left.Foliage.Length} and {again.Foliage.Length} vertices.");
        var detailed = left.DetailedFoliage();
        var repeated = again.DetailedFoliage();
        Require(detailed.Vertices.Length > left.Foliage.Length * 2 && detailed.Vertices.Length <= 36500 &&
            detailed.Vertices.SequenceEqual(repeated.Vertices) && detailed.Indices.SequenceEqual(repeated.Indices),
            "Nearby foliage has bounded, deterministic branches, canopy lobes and curved grass blades.");
        Require(Enumerable.Range(0, left.Material!.Height).All(row =>
            left.Material.Pixels[(row + 1) * left.Material.Width - 1] == right.Material!.Pixels[row * right.Material.Width]),
            "World-projected, anti-tiled PBR inputs produce matching texels across the chunk boundary.");

        using var renderer = new StudioSceneRender(scene, null, fixture);
        var material = renderer.CopyFrame(240, 135, 0);
        var unlit = scene.Copy();
        unlit.Terrain.Foliage = null;
        unlit.Terrain.ReliefMap = null;
        unlit.Terrain.Material.GrassTextures = null;
        unlit.Terrain.Material.Detail = null;
        var flat = renderer.CopyFrame(240, 135, 0, unlit);
        Require(material.Zip(flat).Count(pair => pair.First != pair.Second) > 250,
            "Rendered landscape pixels show map lighting, alpha-relief, and vegetation changes.");

        var unsafeScene = scene.Copy();
        unsafeScene.Terrain.Material.GrassTextures = new StudioTerrainTextureSet { Normal = "../external.png" };
        try { StudioSceneFile.Serialize(unsafeScene); }
        catch (InvalidDataException)
        {
            Console.WriteLine("PASS portable terrain maps, 8K source decoding, painted relief, foliage, and seamless PBR shading");
            return;
        }
        throw new InvalidOperationException("The scene accepted a terrain map outside its portable asset directory.");

        void Write(string name, int width, int height, Color first, Color second)
        {
            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using var fill = new SolidBrush(second);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(first);
                graphics.FillRectangle(fill, 0, 0, width / 2, height / 2);
                graphics.FillRectangle(fill, width / 2, height / 2, width / 2, height / 2);
            }
            bitmap.Save(Path.Combine(fixture, name + ".png"), ImageFormat.Png);
        }
    }

    private static void CheckBrush()
    {
        const int side = 20;
        var pixels = new int[side * side];
        var seed = (int[])pixels.Clone();
        var center = new Vector2(10.5f, 10.5f);
        const int middle = 10 * side + 10;
        TerrainReliefBrush.Stamp(pixels, seed, side, center, 5, .55f, 0, TerrainReliefBrushMode.Raise);
        Require((pixels[middle] & 255) == 255 && (uint)pixels[middle] >> 24 is > 120 and < 155 && pixels[0] == 0,
            "The raise brush retains feathered alpha and leaves untouched canvas transparent.");
        TerrainReliefBrush.Stamp(pixels, seed, side, center, 5, 1, 0, TerrainReliefBrushMode.Lower);
        Require(pixels[middle] == unchecked((int)0xff000000), "The lower brush writes opaque black elevation.");
        TerrainReliefBrush.Stamp(pixels, seed, side, center, 5, 1, 151, TerrainReliefBrushMode.Grayscale);
        Require((pixels[middle] & 255) == 151, "The gray brush writes the chosen elevation value.");
        var preSmooth = (int[])pixels.Clone();
        TerrainReliefBrush.Stamp(pixels, preSmooth, side, center, 8, 1, 0, TerrainReliefBrushMode.Smooth);
        Require(pixels[middle] != preSmooth[middle], "The smooth brush reads the frozen neighborhood at stroke start.");
        TerrainReliefBrush.Stamp(pixels, seed, side, center, 5, 1, 0, TerrainReliefBrushMode.Erase);
        Require((uint)pixels[middle] >> 24 == 0, "The eraser returns painted elevation to transparent procedural terrain.");
    }

    private static void Require(bool condition, string explanation)
    {
        if (!condition) throw new InvalidOperationException(explanation);
    }
}

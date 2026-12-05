using System.Numerics;

namespace ProjectZ.StudioScenes;

internal readonly record struct TerrainRegion(float X, float Z, float Extent)
{
    internal static TerrainRegion Island => new(0, 0, 1.6f);
}

internal sealed class TerrainGeometry
{
    private readonly float[] _axis;
    private readonly StudioTerrain _settings;
    private readonly TerrainMaterialAssets? _assets;
    private readonly bool _highQualityMaterial;
    internal readonly TerrainRegion Region;
    // Water has lower-frequency waves than the land heightfield. Keep its animated pass bounded.
    private const int MaximumWaterGrid = 65;
    private const int PreviewEndlessWaterGrid = 9;
    private const int MinimumCaptureWaterGrid = 17;
    private const int MaximumCaptureWaterGrid = 33;
    private readonly float[] _altitudes;
    private readonly float[] _slopes;
    private readonly int _grid;
    private readonly float _relief;
    private readonly float _waterLevel;
    internal readonly SceneVertex[] Land;
    internal readonly int[] Indices;
    internal readonly SceneVertex[] Water;
    internal readonly int[] WaterIndices;
    internal readonly TerrainWaterVertex[] WaterWaves;
    internal readonly MeshTexture? Material;
    internal readonly bool BakedLighting;
    internal readonly SceneVertex[] Foliage;
    internal readonly int[] FoliageIndices;

    internal static int LandGrid(StudioTerrain settings) =>
        settings.Endless ? Math.Max(5, (settings.Grid - 1) / 4 + 1) : settings.Grid;

    internal static int WaterGrid(StudioTerrain settings, bool highQuality = false)
    {
        var landGrid = LandGrid(settings);
        if (!settings.Endless)
            return Math.Min(landGrid, MaximumWaterGrid);

        // Captures use one denser grid for every world edge. Keep live playback bounded.
        return highQuality ? Math.Clamp(landGrid, MinimumCaptureWaterGrid, MaximumCaptureWaterGrid)
            : Math.Min(landGrid, PreviewEndlessWaterGrid);
    }

    internal TerrainGeometry(StudioTerrain settings, TerrainRegion region, int[] landIndices, int[] waterIndices,
        int waterGrid, TerrainMaterialAssets? assets = null, bool highQualityMaterial = false, bool dynamicLighting = false)
    {
        _grid = LandGrid(settings);
        _settings = settings;
        _assets = assets;
        _highQualityMaterial = highQualityMaterial;
        Region = region;
        _axis = new float[_grid];
        for (var index = 0; index < _grid; index++)
            _axis[index] = Axis((float)index / (_grid - 1), Region.Extent);
        _relief = settings.Relief * 1.45f;
        _waterLevel = settings.WaterLevel;
        var count = checked(_grid * _grid);
        _altitudes = new float[count];
        _slopes = new float[count];
        Land = new SceneVertex[count];
        Indices = landIndices;

        var surface = settings.Material;
        var useTexture = surface.Enabled && surface.TextureStrength > 0;
        var low = StudioColor.Decode(settings.LowColor);
        var high = StudioColor.Decode(settings.HighColor);
        var snow = StudioColor.Decode(settings.SnowColor);

        var lowestAltitude = 1f;
        for (var row = 0; row < _grid; row++)
        for (var column = 0; column < _grid; column++)
        {
            var altitude = Height(settings, Region.X + _axis[column], Region.Z + _axis[row]);
            _altitudes[row * _grid + column] = altitude;
            lowestAltitude = Math.Min(lowestAltitude, altitude);
        }

        var step = 2 * Region.Extent / (_grid - 1);
        for (var row = 0; row < _grid; row++)
        for (var column = 0; column < _grid; column++)
        {
            var offset = row * _grid + column;
            var x = Region.X + _axis[column];
            var z = Region.Z + _axis[row];
            var altitude = _altitudes[offset];
            var onWestOrEast = column == 0 || column == _grid - 1;
            var onNorthOrSouth = row == 0 || row == _grid - 1;
            var sharedEdge = settings.Endless && (onWestOrEast || onNorthOrSouth);
            var west = sharedEdge ? Height(settings, x - step, z) : At(_altitudes, column - 1, row);
            var east = sharedEdge ? Height(settings, x + step, z) : At(_altitudes, column + 1, row);
            var north = sharedEdge ? Height(settings, x, z - step) : At(_altitudes, column, row - 1);
            var south = sharedEdge ? Height(settings, x, z + step) : At(_altitudes, column, row + 1);
            var spacingX = onWestOrEast && !settings.Endless ? step : step * 2;
            var spacingZ = onNorthOrSouth && !settings.Endless ? step : step * 2;
            var normal = Vector3.Normalize(new Vector3((west - east) * _relief / spacingX, 1, (north - south) * _relief / spacingZ));
            var slope = MathF.Acos(Math.Clamp(normal.Y, 0, 1)) * (2f / MathF.PI);
            _slopes[offset] = slope;
            var color = useTexture ? Vector4.One : Vector4.Lerp(BaseColor(low, high, altitude, slope), snow, SnowCover(surface, altitude, slope));
            Land[offset] = new SceneVertex(new Vector3(x, WorldY(altitude), z), normal,
                new Vector2((float)column / (_grid - 1), (float)row / (_grid - 1)),
                color with { W = color.W * BoundaryAlpha(x, z) });
        }

        if (useTexture)
        {
            BakedLighting = surface.Detail is not null || assets?.HasLayers == true;
            Material = CreateMaterial(settings, low, high, snow, dynamicLighting);
        }
        (Foliage, FoliageIndices) = settings.Foliage is { Enabled: true } foliage
            ? TerrainFoliage.Build(this, settings, foliage, detailed: false)
            : ([], []);

        var waterHeight = WorldY(_waterLevel);
        if (settings.ShowWater && (!settings.Endless || WorldY(lowestAltitude) <= waterHeight + TerrainWaterFrame.MaximumDisplacement))
        {
            var grid = waterGrid;
            var color = StudioColor.Decode(settings.WaterColor);
            WaterWaves = new TerrainWaterVertex[grid * grid];
            Water = CreateWater(grid, waterHeight, color);
            WaterIndices = waterIndices;
        }
        else
        {
            Water = [];
            WaterWaves = [];
            WaterIndices = [];
        }
    }

    internal float SurfaceY(float x, float z, bool includeWater)
    {
        var offsetX = x - Region.X;
        var offsetZ = z - Region.Z;
        var outside = Math.Abs(offsetX) > Region.Extent || Math.Abs(offsetZ) > Region.Extent;
        var altitude = outside && _settings.Endless
            ? Height(_settings, x, z)
            : Sample(_altitudes, AxisToUnit(offsetX), AxisToUnit(offsetZ));
        return WorldY(includeWater && Water.Length > 0 ? Math.Max(altitude, _waterLevel) : altitude);
    }

    internal (float Altitude, float Slope, float Height) SurfaceAt(float x, float z)
    {
        var u = AxisToUnit(x - Region.X);
        var v = AxisToUnit(z - Region.Z);
        var altitude = Sample(_altitudes, u, v);
        return (altitude, Sample(_slopes, u, v), WorldY(altitude));
    }

    internal (SceneVertex[] Vertices, int[] Indices) DetailedFoliage() => _settings.Foliage is { Enabled: true } foliage
        ? TerrainFoliage.Build(this, _settings, foliage, detailed: true)
        : ([], []);

    private SceneVertex[] CreateWater(int grid, float height, Vector4 waterColor)
    {
        var vertices = new SceneVertex[grid * grid];
        var axis = new float[grid];
        for (var index = 0; index < grid; index++)
            axis[index] = Axis((float)index / (grid - 1), Region.Extent);
        for (var row = 0; row < grid; row++)
        for (var column = 0; column < grid; column++)
        {
            var x = Region.X + axis[column];
            var z = Region.Z + axis[row];
            var index = row * grid + column;
            vertices[index] = new SceneVertex(new Vector3(x, height, z), Vector3.UnitY, Vector2.Zero,
                waterColor with { W = waterColor.W * BoundaryAlpha(x, z) });
            WaterWaves[index] = TerrainWaterVertex.At(x, z, _settings);
        }
        return vertices;
    }

    internal static int[] CreateIndices(int grid)
    {
        var indices = new int[checked(6 * (grid - 1) * (grid - 1))];
        var offset = 0;
        for (var row = 0; row < grid - 1; row++)
        for (var column = 0; column < grid - 1; column++)
        {
            var corner = row * grid + column;
            indices[offset++] = corner;
            indices[offset++] = corner + grid;
            indices[offset++] = corner + 1;
            indices[offset++] = corner + 1;
            indices[offset++] = corner + grid;
            indices[offset++] = corner + grid + 1;
        }
        return indices;
    }

    private MeshTexture CreateMaterial(StudioTerrain settings, Vector4 low, Vector4 high, Vector4 snow, bool dynamicLighting)
    {
        var surface = settings.Material;
        var enhanced = _highQualityMaterial && _assets?.HasLayers == true;
        var resolution = settings.Endless ? Math.Max(enhanced ? 128 : 24, surface.TextureResolution / 4)
            : Math.Max(enhanced ? 1024 : 64, surface.TextureResolution);
        var texture = new int[checked(resolution * resolution)];
        var sand = StudioColor.Decode(surface.SandColor);
        var soil = StudioColor.Decode(surface.SoilColor);
        var grass = StudioColor.Decode(surface.GrassColor);
        var rock = StudioColor.Decode(surface.RockColor);
        var scale = (double)surface.TextureScale;
        var detail = surface.Detail ?? new StudioTerrainSurfaceDetail();
        for (var row = 0; row < resolution; row++)
        for (var column = 0; column < resolution; column++)
        {
            // Neighboring chunks share the exact material samples along their common edge.
            var u = settings.Endless ? (float)column / (resolution - 1) : (column + .5f) / resolution;
            var v = settings.Endless ? (float)row / (resolution - 1) : (row + .5f) / resolution;
            var worldX = Region.X + Axis(u, Region.Extent);
            var worldZ = Region.Z + Axis(v, Region.Extent);
            var x = worldX * scale;
            var z = worldZ * scale;
            var sampleHeight = Sample(_altitudes, u, v);
            var sampleSlope = Sample(_slopes, u, v);

            // Frequencies are measured in world space, not in viewport pixels or mesh cells.
            var patches = Noise(x * 3.7f + 7, z * 3.7f + 43, settings.Seed + 619);
            var grain = Noise(x * 32f - 21, z * 32f + 11, settings.Seed - 283);
            var bend = Noise(x * .83 + z * .17, z * .53 - x * .27, settings.Seed + 421);
            var vein = Noise(x * 4.2 + bend * 3.8, z * 2.7 + bend * 5.4, settings.Seed + 318);
            var banding = Noise(x * 12 + vein * 6, z * 2.3 + bend * 4 + sampleHeight * 2.1, settings.Seed + 997);
            var altitude = sampleHeight + (patches - .5f) * .11f;
            var slope = sampleSlope + (patches - .5f) * .13f;
            var blend = surface.AltitudeBlend;
            var coast = 1 - Smooth(surface.SandAltitude - blend, surface.SandAltitude + blend, altitude);
            var meadow = Smooth(surface.SandAltitude - .025f, surface.SandAltitude + blend, altitude)
                * (1 - Smooth(surface.GrassAltitude - blend, surface.GrassAltitude + blend, altitude))
                * (1 - Smooth(.25f, .68f, slope));
            meadow *= .68f + .32f * patches;
            var rockMask = Math.Max(Smooth(surface.RockSlope - blend, surface.RockSlope + blend, slope),
                Smooth(surface.GrassAltitude - .025f, surface.GrassAltitude + .22f, altitude) * (.54f + .46f * patches));

            var ice = SnowCover(surface, altitude, slope);
            var soilColor = Shade(soil, .79f + grain * .29f + patches * .08f);
            var grassColor = Shade(grass, .74f + grain * .20f + patches * .19f);
            var sandColor = Shade(sand, .90f + grain * .21f);
            var rockColor = Shade(rock, .69f + banding * .25f + grain * .18f);
            var snowColor = Shade(snow, .88f + .15f * grain);
            var baseColor = BaseColor(low, high, sampleHeight, sampleSlope);
            Vector4 terrain;
            if (BakedLighting)
            {
                const float derivative = .009f;
                var west = Sample(_altitudes, Math.Max(0, u - derivative), v);
                var east = Sample(_altitudes, Math.Min(1, u + derivative), v);
                var north = Sample(_altitudes, u, Math.Max(0, v - derivative));
                var south = Sample(_altitudes, u, Math.Min(1, v + derivative));
                if (settings.Endless && (u < derivative || v < derivative || u > 1 - derivative || v > 1 - derivative))
                {
                    var distance = derivative * Region.Extent * 2;
                    west = Height(settings, worldX - distance, worldZ);
                    east = Height(settings, worldX + distance, worldZ);
                    north = Height(settings, worldX, worldZ - distance);
                    south = Height(settings, worldX, worldZ + distance);
                }
                var slopeScale = _relief / (4 * derivative * Region.Extent);
                var context = new TerrainSurfaceSample(new Vector2(worldX, worldZ), new Vector2(west - east, north - south) * slopeScale,
                    scale, settings.Seed, detail, _assets);
                var cover = (1 - rockMask) * (1 - ice);
                context.Add(StudioTerrainTextureLayer.Soil, soilColor, (1 - meadow) * (1 - coast) * cover);
                context.Add(StudioTerrainTextureLayer.Grass, grassColor, meadow * (1 - coast) * cover);
                context.Add(StudioTerrainTextureLayer.Sand, sandColor, coast * cover);
                context.Add(StudioTerrainTextureLayer.Rock, rockColor, rockMask * (1 - ice));
                context.Add(StudioTerrainTextureLayer.Snow, snowColor, ice);
                terrain = context.Shade(baseColor, surface.TextureStrength, dynamicLighting);
            }
            else
            {
                terrain = Vector4.Lerp(soilColor, grassColor, meadow);
                terrain = Vector4.Lerp(terrain, sandColor, coast);
                terrain = Vector4.Lerp(terrain, rockColor, rockMask);
                terrain = Vector4.Lerp(baseColor, terrain, surface.TextureStrength);
                terrain = Vector4.Lerp(terrain, snowColor, ice);
            }
            texture[row * resolution + column] = StudioColor.EncodeStraight(terrain);
        }
        return new MeshTexture(resolution, resolution, texture, ClampEdges: true, SharedBorder: settings.Endless);
    }

    private static Vector4 BaseColor(Vector4 low, Vector4 high, float altitude, float slope) =>
        Vector4.Lerp(low, high, Smooth(.26f, .70f, altitude + slope * .15f));

    private static float SnowCover(StudioTerrainMaterial surface, float altitude, float slope)
    {
        if (!surface.SnowEnabled) return 0;
        var elevation = Smooth(surface.SnowAltitude - surface.SnowBlend, surface.SnowAltitude + surface.SnowBlend, altitude);
        var accumulation = 1 - Smooth(surface.SnowSlope - surface.SnowBlend, surface.SnowSlope + surface.SnowBlend, slope);
        return elevation * accumulation;
    }

    private static Vector4 Shade(Vector4 color, float value) => color * new Vector4(value, value, value, 1);

    private float Sample(float[] data, float u, float v)
    {
        var gridX = u * (_grid - 1);
        var gridZ = v * (_grid - 1);
        var column = (int)gridX;
        var row = (int)gridZ;
        var blendX = gridX - column;
        var nextColumn = Math.Min(_grid - 1, column + 1);
        var topStart = row * _grid;
        var bottomStart = Math.Min(_grid - 1, row + 1) * _grid;
        var top = Interpolate(data[topStart + column], data[topStart + nextColumn], blendX);
        var bottom = Interpolate(data[bottomStart + column], data[bottomStart + nextColumn], blendX);
        return Interpolate(top, bottom, gridZ - row);
    }

    private float At(float[] data, int x, int z) =>
        data[Math.Clamp(z, 0, _grid - 1) * _grid + Math.Clamp(x, 0, _grid - 1)];
    private float WorldY(float altitude) => (altitude - .42f) * _relief;

    private float BoundaryAlpha(float x, float z) =>
        _settings.Endless ? 1 : 1f - Smooth(.85f, 1f, Math.Max(Math.Abs(x), Math.Abs(z)) / Region.Extent);

    private static float Axis(float unit, float extent) => (unit * 2 - 1) * extent;

    private float AxisToUnit(float offset) => Math.Clamp((offset / Region.Extent + 1f) * .5f, 0, 1);
    private float Height(StudioTerrain settings, float x, float z)
    {
        var frequency = settings.Frequency * .62;
        var warpX = Noise(x * .91 + 11.3, z * .91, settings.Seed - 53) - .5;
        var warpZ = Noise(x * .88, z * .88 + 33.7, settings.Seed + 31) - .5;
        var amplitude = 1f;
        var sum = 0f;
        var weight = 0f;
        for (var octave = 0; octave < 5; octave++)
        {
            var baseHeight = Noise((x + warpX * .42f) * frequency + 13f,
                (z + warpZ * .42f) * frequency + 17f, settings.Seed + octave * 167);
            var crest = 1 - Math.Abs(2 * baseHeight - 1);
            sum += amplitude * Interpolate(baseHeight, crest * crest, settings.Ridge);
            weight += amplitude;
            frequency *= 2.03f;
            amplitude *= .14f + settings.Roughness * .70f;
        }
        var islandFade = settings.Endless ? 0 : Smooth(.52f, 1.02f, Math.Max(Math.Abs(x), Math.Abs(z)) / TerrainRegion.Island.Extent) * .38f;
        var paint = _assets?.ReliefOffset(x, z) ?? 0;
        var elevation = (sum / weight - .5f) * 1.58f + .52f - islandFade;
        if (settings.Material.Detail is { HeightStrength: > 0 } detail)
        {
            // World-space drainage and tilted strata give whole slopes a coherent shape across chunk edges.
            var terrainScale = Math.Sqrt(settings.Frequency * .42);
            var east = (x + warpX * .96) * terrainScale;
            var north = (z + warpZ * .90) * terrainScale;
            var basin = Noise(east * .38 + 81, north * .44 - 23, settings.Seed + 342);
            var channel = Math.Abs(Noise(east * 1.23 + north * .29, north * 1.71 - east * .46, settings.Seed + 517) - .50f);
            var incision = (1 - Smooth(.025f, .19f, channel)) * Smooth(.29f, .58f, elevation);
            var tilt = east * 7.3 + north * 3.8 + basin * 2.6;
            var strata = Noise(tilt, north * 1.82 - east * .78, settings.Seed + 771) - .5f;
            var talus = Noise(east * 21.3 + basin * 3.2, north * 23.8 - warpZ * 2.7, settings.Seed + 643) - .5f;
            elevation += ((basin - .5f) * .32f - incision * .13f + strata * (.04f + .06f * settings.Ridge)
                + talus * (.02f + .035f * settings.Roughness)) * detail.HeightStrength;
        }
        return Math.Clamp(elevation + paint, 0, 1);
    }

    internal static float Noise(double x, double z, int seed)
    {
        var ix = (int)Math.Floor(x);
        var iz = (int)Math.Floor(z);
        var dx = Smooth(0, 1, (float)(x - ix));
        var dz = Smooth(0, 1, (float)(z - iz));
        return Interpolate(Interpolate(Hash(ix, iz, seed), Hash(ix + 1, iz, seed), dx),
            Interpolate(Hash(ix, iz + 1, seed), Hash(ix + 1, iz + 1, seed), dx), dz);
    }

    internal static float Hash(int x, int z, int seed)
    {
        var bits = unchecked((uint)x * 0x6c8e9cf5u ^ (uint)z * 0x91e10da5u ^ (uint)seed * 0x85ebca77u);
        bits ^= bits >> 16;
        bits *= 0x7feb352du;
        bits ^= bits >> 15;
        bits *= 0x846ca68bu;
        bits ^= bits >> 16;
        return (bits & 0xffffffu) / 16777215f;
    }

    private static float Smooth(float low, float high, float value)
    {
        var fraction = Math.Clamp((value - low) / (high - low), 0, 1);
        return fraction * fraction * (3 - 2 * fraction);
    }

    private static float Interpolate(float a, float b, float amount) => a + (b - a) * amount;
}

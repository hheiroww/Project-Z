using System.Text.Json.Serialization;

namespace ProjectZ.StudioScenes;

public enum StudioTerrainAltitudePreset { Coastal, Temperate, Highland, Alpine, Arid }
public enum StudioTerrainTexturePreset { Temperate, Alpine, Desert, Island, Procedural }
public enum StudioTerrainTextureLayer { Sand, Soil, Grass, Rock, Snow }
public enum StudioTerrainTextureChannel { BaseColor, Normal, Roughness, Metallic, AmbientOcclusion, Height }

public sealed record StudioTerrainTextureSet
{
    public string? BaseColor { get; init; }
    public string? Normal { get; init; }
    public string? Roughness { get; init; }
    public string? Metallic { get; init; }
    public string? AmbientOcclusion { get; init; }
    public string? Height { get; init; }
    public float TileSize { get; init; } = 1;
    public bool InvertNormalGreen { get; init; }

    public string? Get(StudioTerrainTextureChannel channel) => channel switch
    {
        StudioTerrainTextureChannel.BaseColor => BaseColor,
        StudioTerrainTextureChannel.Normal => Normal,
        StudioTerrainTextureChannel.Roughness => Roughness,
        StudioTerrainTextureChannel.Metallic => Metallic,
        StudioTerrainTextureChannel.AmbientOcclusion => AmbientOcclusion,
        StudioTerrainTextureChannel.Height => Height,
        _ => throw new ArgumentOutOfRangeException(nameof(channel))
    };

    public StudioTerrainTextureSet With(StudioTerrainTextureChannel channel, string? texture) => channel switch
    {
        StudioTerrainTextureChannel.BaseColor => this with { BaseColor = texture },
        StudioTerrainTextureChannel.Normal => this with { Normal = texture },
        StudioTerrainTextureChannel.Roughness => this with { Roughness = texture },
        StudioTerrainTextureChannel.Metallic => this with { Metallic = texture },
        StudioTerrainTextureChannel.AmbientOcclusion => this with { AmbientOcclusion = texture },
        StudioTerrainTextureChannel.Height => this with { Height = texture },
        _ => throw new ArgumentOutOfRangeException(nameof(channel))
    };
}

public sealed record StudioTerrainMaterial
{
    public const int MinimumTextureResolution = 64;
    public const int MaximumTextureResolution = 1024;

    public bool Enabled { get; set; } = true;
    public int TextureResolution { get; set; } = 256;
    public float TextureScale { get; set; } = 1.35f;
    public float TextureStrength { get; set; } = .72f;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public StudioTerrainTexturePreset TexturePreset { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioTerrainTextureSet? SandTextures { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioTerrainTextureSet? SoilTextures { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioTerrainTextureSet? GrassTextures { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioTerrainTextureSet? RockTextures { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioTerrainTextureSet? SnowTextures { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudioTerrainSurfaceDetail? Detail { get; set; }
    public int SandColor { get; set; } = unchecked((int)0xffb49a68);
    public int SoilColor { get; set; } = unchecked((int)0xff765e50);
    public int GrassColor { get; set; } = unchecked((int)0xff546e49);
    public int RockColor { get; set; } = unchecked((int)0xff787a80);
    public float SandAltitude { get; set; } = .30f;
    public float GrassAltitude { get; set; } = .63f;
    public float RockSlope { get; set; } = .56f;
    public float AltitudeBlend { get; set; } = .09f;
    public bool SnowEnabled { get; set; } = true;
    public float SnowAltitude { get; set; } = .72f;
    public float SnowSlope { get; set; } = .48f;
    public float SnowBlend { get; set; } = .065f;

    public StudioTerrainTextureSet? GetTextures(StudioTerrainTextureLayer layer) => layer switch
    {
        StudioTerrainTextureLayer.Sand => SandTextures,
        StudioTerrainTextureLayer.Soil => SoilTextures,
        StudioTerrainTextureLayer.Grass => GrassTextures,
        StudioTerrainTextureLayer.Rock => RockTextures,
        StudioTerrainTextureLayer.Snow => SnowTextures,
        _ => throw new ArgumentOutOfRangeException(nameof(layer))
    };

    public void SetTextures(StudioTerrainTextureLayer layer, StudioTerrainTextureSet? value)
    {
        switch (layer)
        {
            case StudioTerrainTextureLayer.Sand: SandTextures = value; break;
            case StudioTerrainTextureLayer.Soil: SoilTextures = value; break;
            case StudioTerrainTextureLayer.Grass: GrassTextures = value; break;
            case StudioTerrainTextureLayer.Rock: RockTextures = value; break;
            case StudioTerrainTextureLayer.Snow: SnowTextures = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(layer));
        }
    }

    /// <summary>Applies a set of editable altitude and slope thresholds. Palette and quality are preserved.</summary>
    public void ApplyAltitudePreset(StudioTerrainAltitudePreset preset)
    {
        (SandAltitude, GrassAltitude, RockSlope, AltitudeBlend, SnowEnabled, SnowAltitude, SnowSlope, SnowBlend) = preset switch
        {
            StudioTerrainAltitudePreset.Coastal => (.39f, .72f, .65f, .12f, false, .89f, .43f, .055f),
            StudioTerrainAltitudePreset.Temperate => (.30f, .63f, .56f, .09f, true, .72f, .48f, .065f),
            StudioTerrainAltitudePreset.Highland => (.21f, .58f, .52f, .09f, true, .65f, .54f, .08f),
            StudioTerrainAltitudePreset.Alpine => (.16f, .47f, .48f, .08f, true, .53f, .59f, .07f),
            StudioTerrainAltitudePreset.Arid => (.49f, .56f, .51f, .11f, false, .89f, .36f, .06f),
            _ => throw new ArgumentOutOfRangeException(nameof(preset))
        };
    }

    internal void Validate()
    {
        if (TextureResolution is < MinimumTextureResolution or > MaximumTextureResolution)
            throw new InvalidDataException("The terrain texture size must be between 64 and 1024 samples per side.");
        SceneRanges.Check(TextureScale, .25f, 8, "Terrain texture scale");
        SceneRanges.Check(TextureStrength, 0, 1, "Terrain texture strength");
        if (!Enum.IsDefined(TexturePreset))
            throw new InvalidDataException("The terrain texture preset is unknown.");
        foreach (var layer in Enum.GetValues<StudioTerrainTextureLayer>())
        {
            if (GetTextures(layer) is not { } textures) continue;
            SceneRanges.Check(textures.TileSize, .1f, 16, "Terrain material world tile size");
            foreach (var channel in Enum.GetValues<StudioTerrainTextureChannel>())
                if (textures.Get(channel) is { } path) StudioSceneFile.CheckRelativeTerrainTexture(path);
        }
        Detail?.Validate();
        SceneRanges.Check(SandAltitude, 0, 1, "Sand altitude");
        SceneRanges.Check(GrassAltitude, 0, 1, "Grass altitude");
        SceneRanges.Check(RockSlope, 0, 1, "Rock slope");
        SceneRanges.Check(AltitudeBlend, .005f, .40f, "Terrain altitude blend");
        SceneRanges.Check(SnowAltitude, 0, 1, "Snow altitude");
        SceneRanges.Check(SnowSlope, 0, 1, "Snow slope");
        SceneRanges.Check(SnowBlend, .005f, .40f, "Snow blend");
    }
}

public sealed record StudioTerrainSurfaceDetail
{
    public float NormalStrength { get; init; } = .7f;
    public float Roughness { get; init; } = .7f;
    public float Metallic { get; init; }
    public float AmbientOcclusion { get; init; } = .65f;
    public float HeightStrength { get; init; } = .45f;
    public float AntiTiling { get; init; } = .85f;

    internal void Validate()
    {
        SceneRanges.Check(NormalStrength, 0, 2, "Terrain normal strength");
        SceneRanges.Check(Roughness, .045f, 1, "Terrain surface roughness");
        SceneRanges.Check(Metallic, 0, 1, "Terrain metallic");
        SceneRanges.Check(AmbientOcclusion, 0, 1, "Terrain ambient occlusion");
        SceneRanges.Check(HeightStrength, 0, 1, "Terrain height strength");
        SceneRanges.Check(AntiTiling, 0, 1, "Terrain anti-tiling");
    }
}

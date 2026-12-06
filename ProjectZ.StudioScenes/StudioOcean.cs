namespace ProjectZ.StudioScenes;

public enum StudioOceanOpticsPreset { ClearCoast, DeepOcean }

/// <summary>Physical wind, water and light settings for an open-ocean Studio scene.</summary>
public sealed record StudioOcean
{
    public int Seed { get; set; } = 173;
    public int FftResolution { get; set; } = 128;
    public float WindSpeed { get; set; } = 12;
    public float WindDirection { get; set; } = 28;
    public float Fetch { get; set; } = 42_000;
    public float Depth { get; set; } = 70;
    public float Swell { get; set; } = .45f;
    public float Choppiness { get; set; } = 1.28f;
    public float WaveScale { get; set; } = .87f;
    public float Foam { get; set; } = .82f;
    public float Spray { get; set; } = .8f;
    public float AudioResponse { get; set; } = .28f;
    public float EyeHeight { get; set; } = 3.2f;
    public float SunElevation { get; set; } = 17;
    public float SunAzimuth { get; set; } = 18;
    public float SunIntensity { get; set; } = 1;
    public float CloudCoverage { get; set; } = .56f;
    public float Haze { get; set; } = .86f;
    public float Roughness { get; set; } = .14f;
    public float WaterClarity { get; set; } = .72f;
    public float SubsurfaceScattering { get; set; } = 1f;
    public float SeabedRelief { get; set; }
    public float RefractionIndex { get; set; } = 1.333f;
    public int WaterColor { get; set; } = unchecked((int)0xffffffff);
    public int FoamColor { get; set; } = unchecked((int)0xffdae8ed);
    public int SandColor { get; set; } = unchecked((int)0xff847c69);
    public int SunColor { get; set; } = unchecked((int)0xfffff8ea);

    /// <summary>Changes water depth and optics without altering camera or wind settings.</summary>
    public void ApplyOpticsPreset(StudioOceanOpticsPreset preset)
    {
        switch (preset)
        {
            case StudioOceanOpticsPreset.ClearCoast:
                Depth = 3.8f;
                WaterClarity = .96f;
                SubsurfaceScattering = 1f;
                SeabedRelief = .85f;
                break;
            case StudioOceanOpticsPreset.DeepOcean:
                Depth = 70f;
                WaterClarity = .72f;
                SubsurfaceScattering = 1f;
                SeabedRelief = 0f;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(preset));
        }
        RefractionIndex = 1.333f;
    }

    public void Validate()
    {
        if (FftResolution is not (64 or 128 or 256))
            throw new InvalidDataException("Ocean FFT resolution must be 64, 128, or 256.");
        SceneRanges.Check(WindSpeed, 1, 35, "Ocean wind speed");
        SceneRanges.Check(WindDirection, -3600, 3600, "Ocean wind direction");
        SceneRanges.Check(Fetch, 100, 1_000_000, "Ocean wind fetch");
        SceneRanges.Check(Depth, 1, 1000, "Ocean depth");
        SceneRanges.Check(Swell, 0, 1, "Ocean swell");
        SceneRanges.Check(Choppiness, 0, 3, "Ocean choppiness");
        SceneRanges.Check(WaveScale, 0, 3, "Ocean wave scale");
        SceneRanges.Check(Foam, 0, 2, "Ocean foam");
        SceneRanges.Check(Spray, 0, 2, "Ocean spray");
        SceneRanges.Check(AudioResponse, 0, 2, "Ocean audio response");
        SceneRanges.Check(EyeHeight, .5f, 150, "Ocean eye height");
        SceneRanges.Check(SunElevation, -10, 90, "Ocean sun elevation");
        SceneRanges.Check(SunAzimuth, -3600, 3600, "Ocean sun azimuth");
        SceneRanges.Check(SunIntensity, 0, 3, "Ocean sun intensity");
        SceneRanges.Check(CloudCoverage, 0, 1, "Ocean cloud coverage");
        SceneRanges.Check(Haze, 0, 2, "Ocean haze");
        SceneRanges.Check(Roughness, .025f, .75f, "Ocean roughness");
        SceneRanges.Check(WaterClarity, 0, 1, "Water clarity");
        SceneRanges.Check(SubsurfaceScattering, 0, 2, "Water subsurface scattering");
        SceneRanges.Check(SeabedRelief, 0, 1, "Seabed relief");
        SceneRanges.Check(RefractionIndex, 1.30f, 1.40f, "Water refraction index");
    }
}

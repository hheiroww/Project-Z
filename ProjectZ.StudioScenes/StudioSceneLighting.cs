using System.Numerics;

namespace ProjectZ.StudioScenes;

public enum StudioRayQuality { Disabled, Fast, Balanced, High }

/// <summary>Authorable direct lights and one-bounce lighting for a Studio scene.</summary>
public sealed record StudioSceneLighting
{
    public const int MaximumDirectionalLights = 4;
    public bool Enabled { get; set; } = true;
    public float AmbientStrength { get; set; } = .27f;
    public float Exposure { get; set; }
    public float Reflections { get; set; } = .45f;
    public float BounceStrength { get; set; } = .28f;
    public bool Shadows { get; set; } = true;
    public StudioRayQuality RayQuality { get; set; } = StudioRayQuality.Fast;
    public List<StudioDirectionalLight> DirectionalLights { get; set; } = [new()];

    public bool Equals(StudioSceneLighting? other) => ReferenceEquals(this, other) ||
        (other is not null && Enabled == other.Enabled && AmbientStrength == other.AmbientStrength &&
         Exposure == other.Exposure && Reflections == other.Reflections && BounceStrength == other.BounceStrength &&
         Shadows == other.Shadows && RayQuality == other.RayQuality &&
         (ReferenceEquals(DirectionalLights, other.DirectionalLights) ||
          (DirectionalLights is not null && other.DirectionalLights is not null &&
           DirectionalLights.SequenceEqual(other.DirectionalLights))));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Enabled);
        hash.Add(AmbientStrength);
        hash.Add(Exposure);
        hash.Add(Reflections);
        hash.Add(BounceStrength);
        hash.Add(Shadows);
        hash.Add(RayQuality);
        if (DirectionalLights is not null)
            foreach (var light in DirectionalLights)
                hash.Add(light);
        return hash.ToHashCode();
    }

    internal StudioSceneLighting Copy() => this with
    {
        DirectionalLights = DirectionalLights.Select(light => light with { }).ToList()
    };

    internal void Validate()
    {
        SceneRanges.Check(AmbientStrength, 0, 2, "Ambient strength");
        SceneRanges.Check(Exposure, -5, 5, "Lighting exposure");
        SceneRanges.Check(Reflections, 0, 1, "Reflection strength");
        SceneRanges.Check(BounceStrength, 0, 1, "Bounce strength");
        if (!Enum.IsDefined(RayQuality) || DirectionalLights is null || DirectionalLights.Count > MaximumDirectionalLights)
            throw new InvalidDataException("The Studio scene lighting rig is invalid.");
        var usedSlots = 0;
        foreach (var light in DirectionalLights)
        {
            if (light is null || string.IsNullOrWhiteSpace(light.Name) || light.Name.Length > 48)
                throw new InvalidDataException("A directional light needs a name of up to 48 characters.");
            if (light.Slot is < 1 or > MaximumDirectionalLights || (usedSlots & (1 << light.Slot)) != 0)
                throw new InvalidDataException("Directional lights must have distinct slots between 1 and 4.");
            usedSlots |= 1 << light.Slot;
            SceneRanges.Check(light.Heading, -360, 360, "Light heading");
            SceneRanges.Check(light.Elevation, -89, 89, "Light elevation");
            SceneRanges.Check(light.Intensity, 0, 8, "Light intensity");
        }
    }
}

public sealed record StudioDirectionalLight
{
    public int Slot { get; set; } = 1;
    public string Name { get; set; } = "Sun";
    public bool Enabled { get; set; } = true;
    public float Heading { get; set; } = -35;
    public float Elevation { get; set; } = 42;
    public float Intensity { get; set; } = 1.15f;
    public int Color { get; set; } = unchecked((int)0xffffe8ca);
    public bool CastShadows { get; set; } = true;

    internal Vector3 Direction
    {
        get
        {
            const float radians = MathF.PI / 180;
            var (sinHeading, cosHeading) = MathF.SinCos(Heading * radians);
            var (sinElevation, cosElevation) = MathF.SinCos(Elevation * radians);
            return new Vector3(sinHeading * cosElevation, sinElevation, cosHeading * cosElevation);
        }
    }
}

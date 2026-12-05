using System.Numerics;

namespace ProjectZ.StudioScenes;

/// <summary>Controls a world-space cloud layer and sunlight scattered by the atmosphere.</summary>
public sealed record StudioVolumetricSettings
{
    public bool CloudsEnabled { get; set; } = true;
    public bool LightShaftsEnabled { get; set; } = true;
    public int Seed { get; set; } = 307;
    public float Coverage { get; set; } = .54f;
    public float Density { get; set; } = .7f;
    public float Altitude { get; set; } = 5.5f;
    public float Thickness { get; set; } = 2.5f;
    public float CloudScale { get; set; } = 1;
    public float WindSpeed { get; set; } = .13f;
    public float WindDirection { get; set; } = 65;
    public float ShaftStrength { get; set; } = .5f;
    public float SunElevation { get; set; } = 18;
    public float SunAzimuth { get; set; } = 32;
    public float SunIntensity { get; set; } = 1;

    internal void Validate()
    {
        SceneRanges.Check(Coverage, 0, 1, "Cloud coverage");
        SceneRanges.Check(Density, 0, 2, "Cloud density");
        SceneRanges.Check(Altitude, .25f, 64, "Cloud altitude");
        SceneRanges.Check(Thickness, .1f, 24, "Cloud thickness");
        SceneRanges.Check(CloudScale, .25f, 4, "Cloud scale");
        SceneRanges.Check(WindSpeed, 0, 2, "Cloud wind speed");
        SceneRanges.Check(WindDirection, 0, 360, "Cloud wind direction");
        SceneRanges.Check(ShaftStrength, 0, 2, "Light shaft intensity");
        SceneRanges.Check(SunElevation, -12, 89, "Atmosphere sun elevation");
        SceneRanges.Check(SunAzimuth, 0, 360, "Atmosphere sun azimuth");
        SceneRanges.Check(SunIntensity, 0, 4, "Atmosphere sun intensity");
    }
}

internal readonly record struct StudioAtmosphereSun(Vector3 Direction, Vector3 Color, float Intensity)
{
    internal static StudioAtmosphereSun For(StudioScene scene)
    {
        if (scene.Lighting is { Enabled: true } rig &&
            rig.DirectionalLights.FirstOrDefault(static light => light.Enabled) is { } authored)
            return new(authored.Direction, StudioOceanGpu.Linear(authored.Color), authored.Intensity);

        if (scene.HasOcean)
            return new(DirectionAt(scene.Ocean.SunElevation, scene.Ocean.SunAzimuth),
                StudioOceanGpu.Linear(scene.Ocean.SunColor), scene.Ocean.SunIntensity);

        var volume = scene.Sky.Volumetrics!;
        return new(DirectionAt(volume.SunElevation, volume.SunAzimuth), new(1, .83f, .64f), volume.SunIntensity);
    }

    private static Vector3 DirectionAt(float elevation, float azimuth)
    {
        const float radians = MathF.PI / 180;
        var (sinElevation, cosElevation) = MathF.SinCos(elevation * radians);
        var (sinAzimuth, cosAzimuth) = MathF.SinCos(azimuth * radians);
        return new(-sinAzimuth * cosElevation, sinElevation, -cosAzimuth * cosElevation);
    }
}

/// <summary>Single scattering in a bounded, vertically stratified medium.</summary>
internal readonly struct StudioVolumetricField
{
    internal const float OceanMetresPerUnit = 120;
    internal const float MaximumDistance = 140;
    private const float MaximumPathWithinCloud = 42;
    private readonly float _coverage, _extinction, _lower, _upper, _inverseThickness, _detail, _shafts;
    private readonly int _steps, _lightSteps, _shaftSteps;
    private readonly Vector2 _wind;
    private readonly uint _seed;
    private readonly StudioAtmosphereSun _sun;
    private readonly Vector3 _ambient;
    private readonly bool _drawSun;

    internal StudioVolumetricField(StudioScene scene, double seconds, bool highQuality)
    {
        var settings = scene.Sky.Volumetrics!;
        _coverage = settings.Coverage;
        _extinction = settings.CloudsEnabled && _coverage > 0 ? settings.Density * 1.85f : 0;
        _lower = settings.Altitude;
        _upper = _lower + settings.Thickness;
        _inverseThickness = 1 / settings.Thickness;
        _detail = .31f / settings.CloudScale;
        _shafts = settings.LightShaftsEnabled ? settings.ShaftStrength : 0;
        _wind = Wind(settings, seconds);
        _seed = unchecked((uint)settings.Seed);
        _sun = StudioAtmosphereSun.For(scene);
        _ambient = Vector3.Lerp(new(.083f, .110f, .147f), StudioOceanGpu.Linear(scene.Sky.HorizonColor), .18f);
        _steps = highQuality ? 27 : 17;
        _lightSteps = highQuality ? 5 : 3;
        _shaftSteps = highQuality ? 8 : 5;
        _drawSun = !scene.HasOcean;
    }

    internal static Vector2 Wind(StudioVolumetricSettings settings, double seconds)
    {
        var (sin, cos) = Math.SinCos(settings.WindDirection * Math.PI / 180);
        var travel = (double)settings.WindSpeed * seconds * (.31 / settings.CloudScale);
        return new((float)Math.IEEERemainder(travel * sin, 8192), (float)Math.IEEERemainder(travel * cos, 8192));
    }

    internal static bool IsActive(StudioVolumetricSettings? settings) => settings is not null &&
        (HasClouds(settings) ||
         settings.LightShaftsEnabled && settings.ShaftStrength > 0);

    internal static bool HasClouds(StudioVolumetricSettings? settings) =>
        settings is { CloudsEnabled: true, Coverage: > 0, Density: > 0 };

    internal Vector4 Trace(Vector3 eye, Vector3 direction, float maximumDistance, bool includeHaze = true)
    {
        var limit = MathF.Min(MathF.Max(0, maximumDistance), MaximumDistance);
        var cosine = Vector3.Dot(direction, _sun.Direction);
        var daylight = Smooth(-.025f, .12f, _sun.Direction.Y) * _sun.Intensity;
        var light = _sun.Color * daylight;
        var forward = MathF.Min(3.2f, Phase(cosine, .62f));
        var haze = includeHaze ? TraceHaze(eye, direction, limit, light, cosine) : Vector3.Zero;
        if (_drawSun && limit >= MaximumDistance && daylight > 0)
            haze += light * (.18f * MathF.Pow(MathF.Max(0, cosine), 72) +
                1.2f * Smooth(.99956f, .99982f, cosine));

        if (_extinction == 0 || !LayerInterval(eye.Y, direction.Y, _lower, _upper, limit, out var start, out var end))
            return new(haze, 1);

        var distance = MathF.Min(end - start, MaximumPathWithinCloud);
        var step = distance / _steps;
        var point = eye + direction * (start + step * .5f);
        var advance = direction * step;
        var transmittance = 1f;
        var radiance = Vector3.Zero;
        for (var sample = 0; sample < _steps && transmittance > .014f; sample++, point += advance)
        {
            var opticalDepth = Density(point) * step;
            if (opticalDepth <= .0001f)
                continue;
            var blocked = Shadow(point);
            var scattered = 1 - MathF.Exp(-opticalDepth);
            var illumination = _ambient + light * (.045f + .37f * blocked) * (.61f + .12f * forward);
            radiance += illumination * (transmittance * scattered);
            transmittance *= 1 - scattered;
        }
        radiance += haze * (.60f + .40f * transmittance);
        return new(SoftHighlight(radiance), transmittance);
    }

    private Vector3 TraceHaze(Vector3 eye, Vector3 direction, float limit, Vector3 sun, float cosine)
    {
        if (_shafts == 0 || sun.LengthSquared() < 1e-7f ||
            !LayerInterval(eye.Y, direction.Y, 0, _lower, limit, out var start, out var end))
            return Vector3.Zero;

        var path = MathF.Min(end - start, 68);
        var step = path / _shaftSteps;
        var point = eye + direction * (start + step * .5f);
        var advance = direction * step;
        var integral = 0f;
        for (var i = 0; i < _shaftSteps; i++, point += advance)
        {
            var airDensity = MathF.Exp(-MathF.Max(point.Y, 0) * (.90f / _lower));
            var lit = Shadow(point);
            integral += airDensity * lit;
        }
        var phase = MathF.Min(3.6f, Phase(cosine, .70f));
        return sun * (_shafts * .0047f * step * integral * (.065f + .45f * phase) * MathF.Exp(-start * .016f));
    }

    private float Shadow(Vector3 point)
    {
        if (_extinction == 0)
            return 1;
        var direction = _sun.Direction;
        if (direction.Y <= .014f || !LayerInterval(point.Y, direction.Y, _lower, _upper, MaximumPathWithinCloud,
                out var start, out var end))
            return 1;
        var distance = MathF.Min(end - start, 14);
        var step = distance / _lightSteps;
        var current = point + direction * (start + step * .5f);
        var advance = direction * step;
        var integrated = 0f;
        for (var i = 0; i < _lightSteps; i++, current += advance)
            integrated += Density(current);
        return MathF.Exp(-1.22f * step * integrated);
    }

    private float Density(Vector3 position)
    {
        var y = (position.Y - _lower) * _inverseThickness;
        var envelope = Smooth(0, .17f, y) * (1 - Smooth(.45f, 1, y));
        if (envelope <= 0)
            return 0;
        var p = new Vector3(position.X * _detail - _wind.X, y * 1.88f, position.Z * _detail - _wind.Y);
        var weather = Noise(p * new Vector3(.5f, .30f, .5f) + new Vector3(14.31f, 7.4f, -9.22f));
        var density = .46f * Noise(p) + .23f * weather + .18f * Noise(p * 2 + new Vector3(7.31f)) +
            .095f * Noise(p * 4 - new Vector3(6.57f)) + .035f * Noise(p * 8 + new Vector3(21.37f));
        var threshold = .76f - .45f * _coverage + .065f * y;
        return Math.Clamp((density - threshold) * 4.6f, 0, 1) * _extinction * envelope;
    }

    private float Noise(Vector3 point)
    {
        var lower = new Vector3(MathF.Floor(point.X), MathF.Floor(point.Y), MathF.Floor(point.Z));
        var fraction = point - lower;
        var fade = fraction * fraction * (new Vector3(3) - 2 * fraction);
        var x = (int)lower.X;
        var y = (int)lower.Y;
        var z = (int)lower.Z;
        var low = Lerp(Lerp(Hash(x, y, z), Hash(x + 1, y, z), fade.X),
            Lerp(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), fade.X), fade.Y);
        var high = Lerp(Lerp(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), fade.X),
            Lerp(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), fade.X), fade.Y);
        return Lerp(low, high, fade.Z);
    }

    private float Hash(int x, int y, int z)
    {
        unchecked
        {
            var value = (uint)(x & 4095) * 73856093u ^ (uint)(y & 4095) * 19349663u ^
                (uint)(z & 4095) * 83492791u ^ _seed;
            value ^= value >> 16;
            value *= 0x7feb352d;
            value ^= value >> 15;
            value *= 0x846ca68b;
            return ((value ^ (value >> 16)) & 0xffff) * (1f / 65535);
        }
    }

    private static bool LayerInterval(float height, float slope, float lower, float upper, float limit, out float start, out float end)
    {
        if (MathF.Abs(slope) < .00001f)
        {
            start = 0;
            end = limit;
            return height > lower && height < upper && end > 0;
        }
        var a = (lower - height) / slope;
        var b = (upper - height) / slope;
        start = MathF.Max(0, MathF.Min(a, b));
        end = MathF.Min(limit, MathF.Max(a, b));
        return end > start + .0001f;
    }

    private static float Phase(float cosine, float g)
    {
        var denominator = MathF.Max(.001f, 1 + g * g - 2 * g * Math.Clamp(cosine, -1, 1));
        return (1 - g * g) / (denominator * MathF.Sqrt(denominator));
    }

    private static Vector3 SoftHighlight(Vector3 radiance)
    {
        var maximum = MathF.Max(radiance.X, MathF.Max(radiance.Y, radiance.Z));
        if (maximum <= .68f)
            return radiance;
        var shoulder = .68f + .30f * (1 - MathF.Exp(-((maximum - .68f) / .30f)));
        return radiance * (shoulder / maximum);
    }

    private static float Smooth(float low, float high, float value)
    {
        var position = Math.Clamp((value - low) / (high - low), 0, 1);
        return position * position * (3 - 2 * position);
    }

    private static float Lerp(float a, float b, float amount) => a + (b - a) * amount;
}

using System.Numerics;

namespace ProjectZ.StudioScenes;

/// <summary>Draws the shared FFT ocean in linear light, including its reflected sky, scattering and foam.</summary>
internal sealed class StudioOceanRender
{
    private static readonly Vector3 Up = Vector3.UnitY;
    private readonly record struct Tints(Vector3 Water, Vector3 Foam, Vector3 Sand, Vector3 Sun);
    private readonly record struct WaterColumn(float AirToWater, Vector3 Extinction, Vector3 Scattering, Vector3 Skylight)
    {
        internal static WaterColumn From(StudioScene scene)
        {
            var ocean = scene.Ocean;
            var turbidity = 1 - ocean.WaterClarity;
            var absorption = new Vector3(.27f, .047f, .019f) + turbidity * new Vector3(.12f, .17f, .19f);
            var scattering = (new Vector3(.011f, .026f, .040f) + turbidity * new Vector3(.10f, .13f, .14f))
                * ocean.SubsurfaceScattering;
            var skylight = new Vector3(.075f) + .29f * StudioOceanGpu.Linear(scene.Sky.HorizonColor);
            return new WaterColumn(1f / ocean.RefractionIndex, absorption + scattering, scattering, skylight);
        }
    }
    private readonly SpectralOcean _waves = new();
    private StudioVolumetricRenderer? _volumetrics;
    private int[] _pixels = [];

    public ReadOnlySpan<int> Draw(int width, int height, double seconds, StudioScene scene,
        StudioCameraPose pose, StudioSignal signal, bool highQuality)
    {
        var ocean = scene.Ocean;
        var source = StudioAtmosphereSun.For(scene);
        var tints = new Tints(StudioOceanGpu.Linear(ocean.WaterColor), StudioOceanGpu.Linear(ocean.FoamColor),
            StudioOceanGpu.Linear(ocean.SandColor), source.Color);
        _waves.Update(ocean, seconds, signal, highQuality);
        if (_pixels.Length != checked(width * height))
            _pixels = new int[width * height];

        var (sy, cy) = MathF.SinCos(Radians(pose.Camera.Yaw));
        var (sp, cp) = MathF.SinCos(Radians(pose.Camera.Pitch));
        var (sr, cr) = MathF.SinCos(Radians(pose.Camera.Roll));
        var forward = new Vector3(-sy * cp, -sp, -cy * cp);
        var right = new Vector3(cy, 0, -sy);
        var up = Vector3.Cross(right, forward);
        var scale = MathF.Tan(Radians(pose.Camera.FieldOfView) / 2) / pose.Camera.Zoom;
        var horizontal = (right * cr + up * sr) * scale * width / height;
        var vertical = (up * cr - right * sr) * scale;
        var eye = new Vector3(pose.X, pose.OceanHeight(ocean.EyeHeight), pose.Z);
        var sun = source.Direction;
        var column = WaterColumn.From(scene);
        var sunInWater = RefractIntoWater(-sun, Up, sun.Y, column.AirToWater);
        var daylight = Smooth(-.025f, .11f, sun.Y) * source.Intensity;
        var sunlight = tints.Sun * (daylight * Math.Clamp(sun.Y * 4, 0, 1)
            * (1 - DielectricFresnel(MathF.Abs(sun.Y), MathF.Max(.09f, -sunInWater.Y), column.AirToWater)));
        var volume = StudioVolumetricField.IsActive(scene.Sky.Volumetrics) ? _volumetrics ??= new() : null;
        volume?.PrepareOcean(width, height, eye, forward, horizontal, vertical, scene, seconds, highQuality);
        var sky = new OceanSky(scene.Sky, ocean, source, volume);
        var footprint = 2 * scale / height;
        var workers = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 12) };
        Parallel.For(0, height, workers, y =>
        {
            var row = forward + vertical * (1 - (2 * (y + .5f) / height));
            for (var x = 0; x < width; x++)
            {
                var ray = Vector3.Normalize(row + horizontal * (2 * (x + .5f) / width - 1));
                var water = ray.Y < -.0008f;
                var light = water
                    ? ShadeWater(ray, eye, sun, sunInWater, sunlight, daylight, sky, footprint, ocean, column, tints, highQuality)
                    : sky.Color(ray, clouds: true);
                if (volume is not null)
                    light = volume.OceanColor(x, y, water, light);
                _pixels[y * width + x] = !water && !scene.Sky.Enabled ? 0 : ToBgra(light);
            }
        });
        return _pixels;
    }

    private Vector3 ShadeWater(Vector3 ray, Vector3 eye, Vector3 sun, Vector3 sunInWater, Vector3 sunlight, float daylight,
        OceanSky sky, float pixelAngle, StudioOcean ocean, WaterColumn column, Tints tints, bool highQuality)
    {
        float fall = -ray.Y;
        float planeHit = MathF.Min(3800, eye.Y / fall);
        float distance = planeHit;
        // In a grazing view a small crest moves the intersection a long way. Limit the search to its
        // local footprint, where the selected cascades still have resolved geometry.
        float correction = MathF.Min(planeHit * .42f, 22f);
        float nearWave = Smooth(.018f, .145f, fall);
        float footprint = planeHit * pixelAngle / MathF.Max(.14f, MathF.Sqrt(fall));
        for (var step = 0; step < (highQuality ? 2 : 1); step++)
        {
            var pos = eye + ray * distance;
            var height = _waves.SampleHeight(pos.X, pos.Z, footprint);
            distance += (Math.Clamp(planeHit - height / MathF.Max(.06f, fall) * nearWave,
                planeHit - correction, planeHit + correction) - distance) * .66f;
        }

        var hit = eye + ray * distance;
        var wave = _waves.Sample(hit.X, hit.Z, footprint);
        // The field describes displaced world positions. Invert its horizontal offset once to keep
        // a crest's normal, spray and parallax aligned with the same displaced surface.
        if (highQuality && footprint < .52f)
            wave = _waves.Sample(hit.X - .59f * wave.Displacement.X, hit.Z - .59f * wave.Displacement.Z, footprint);
        var normal = Vector3.Normalize(Vector3.Lerp(Up, wave.Normal, 1 - .24f * Smooth(.16f, 1.8f, footprint)));
        var view = -ray;
        var facing = Vector3.Dot(normal, view);
        if (facing < .002f)
            normal = Vector3.Normalize(Vector3.Lerp(normal, Up, Math.Clamp((.002f - facing) / (fall - facing + .0001f), 0, 1)));
        var incidentCosine = Math.Clamp(Vector3.Dot(normal, view), 0, 1);
        var refraction = RefractIntoWater(ray, normal, Vector3.Dot(normal, view), column.AirToWater);
        var reflected = Vector3.Reflect(ray, normal);
        var foam = Math.Clamp(wave.Foam, 0, 1);
        var foamCoverage = Smooth(.29f, .88f, foam) * Smooth(-.15f, .37f, wave.Height + foam * .32f);
        if (foamCoverage > .015f && footprint < 1.25f)
        {
            var frothPoint = new Vector2(hit.X, hit.Z) + new Vector2(wave.Displacement.X, wave.Displacement.Z);
            var bubbles = .70f * Noise(frothPoint * 2.9f) + .30f * Noise(frothPoint * 8.4f);
            foamCoverage *= Lerp(.50f + .48f * Smooth(.20f, .74f, bubbles), .72f, Smooth(.07f, 1.25f, footprint));
        }
        var surfaceRoughness = Math.Clamp(ocean.Roughness + .14f * foam + .062f * Smooth(32, 420, distance), .025f, .90f);
        var fresnel = DielectricFresnel(incidentCosine, Math.Clamp(-Vector3.Dot(normal, refraction), 0, 1), column.AirToWater);

        // Water/FFTWater.shader by Garrett Gunnell, MIT. Modified for Project-Z.
        // The companion spectral field supplies displacement, slope and determinant-derived foam.
        var sum = sun + view;
        var halfway = sum.LengthSquared() > .000001f ? Vector3.Normalize(sum) : normal;
        var diffuseLight = MathF.Max(0, Vector3.Dot(normal, sun));
        var specularFresnel = Fresnel(Vector3.Dot(halfway, view), surfaceRoughness, column.AirToWater);
        var masking = 1 / (1 + SmithBeckmann(Vector3.Dot(normal, view), surfaceRoughness)
            + SmithBeckmann(diffuseLight, surfaceRoughness));
        var highlight = .63f * specularFresnel * masking * Beckmann(Vector3.Dot(normal, halfway), surfaceRoughness)
            * Smooth(0, .10f, diffuseLight) / MathF.Max(.07f, 4 * incidentCosine);
        var transmitted = TransmittedLight(hit, wave, refraction, sun, sunInWater, sunlight, footprint, ocean, column, tints, highQuality);
        var reflectedSkyRay = Vector3.Normalize(new Vector3(reflected.X,
            MathF.Max(.002f, reflected.Y) + surfaceRoughness * .18f, reflected.Z));
        var reflection = sky.Reflection(reflectedSkyRay, highQuality && footprint < .56f && reflected.Y > .12f);
        var skyVisibility = Smooth(-.10f - surfaceRoughness * .55f, .019f, reflected.Y);
        reflection = Vector3.Lerp(transmitted * .64f, reflection, skyVisibility);
        var water = Vector3.Lerp(transmitted, reflection, fresnel) +
            tints.Sun * (MathF.Min(2.3f, highlight) * daylight * (1 - .54f * foamCoverage));
        water = Vector3.Lerp(water, tints.Foam * (.76f + .34f * diffuseLight), foamCoverage * .95f);
        float fog = 1 - MathF.Exp(-distance * .0041f * ocean.Haze);
        return Vector3.Lerp(water, sky.Color(ray, clouds: false, sunDisk: false), fog);
    }

    private static Vector3 RefractIntoWater(Vector3 incident, Vector3 normal, float cosine, float indexRatio)
    {
        var refractedCosine = MathF.Sqrt(MathF.Max(0, 1 - indexRatio * indexRatio * (1 - cosine * cosine)));
        return indexRatio * incident + (indexRatio * cosine - refractedCosine) * normal;
    }

    private static float DielectricFresnel(float incidentCosine, float refractedCosine, float indexRatio)
    {
        var perpendicular = (indexRatio * incidentCosine - refractedCosine) / (indexRatio * incidentCosine + refractedCosine);
        var parallel = (incidentCosine - indexRatio * refractedCosine) / (incidentCosine + indexRatio * refractedCosine);
        return .5f * (perpendicular * perpendicular + parallel * parallel);
    }

    private Vector3 TransmittedLight(Vector3 hit, StudioOceanSample wave, Vector3 refracted, Vector3 sun,
        Vector3 sunInWater, Vector3 sunlight, float footprint, StudioOcean ocean, WaterColumn column, Tints tints, bool quality)
    {
        var depth = MathF.Max(.12f, ocean.Depth + hit.Y);
        var viewDown = MathF.Max(.05f, -refracted.Y);
        var position = new Vector2(hit.X, hit.Z);
        var projected = new Vector2(refracted.X, refracted.Z);
        var seeBed = refracted.Y < -.08f && ocean.Depth < 56f;
        if (seeBed && ocean.SeabedRelief > 0)
        {
            for (var sample = 0; sample < 2; sample++)
                depth = MathF.Max(.12f, hit.Y + SeabedDepth(position + projected * MathF.Min(64, depth / viewDown), ocean));
        }
        var sunDown = MathF.Max(.09f, -sunInWater.Y);
        var path = MathF.Min(110, depth / viewDown);
        var sunExtinction = column.Extinction * (1 + viewDown / sunDown);
        var cosine = Math.Clamp(Vector3.Dot(refracted, -sunInWater), -1, 1);
        const float anisotropy = .73f;
        var phaseBase = 1 + anisotropy * anisotropy - 2 * anisotropy * cosine;
        var phase = .38f + .62f * MathF.Min(3.5f, (1 - anisotropy * anisotropy) / (phaseBase * MathF.Sqrt(phaseBase)));
        var viewTransmission = Transmission(column.Extinction, path);
        var sunTransmission = Transmission(sunExtinction, path);
        var ambient = column.Skylight * column.Scattering * ((Vector3.One - viewTransmission) / column.Extinction);
        var direct = sunlight * column.Scattering * ((Vector3.One - sunTransmission) / sunExtinction) * phase;
        var backlight = Smooth(.18f, .77f, Vector2.Dot(projected, new Vector2(sun.X, sun.Z))) * (1 - Smooth(.32f, .75f, sun.Y));
        var thinCrest = Smooth(.04f, .56f, wave.Height) * Smooth(.11f, .55f, wave.Slope.Length())
            * (1 - Smooth(.35f, 1.25f, footprint));
        var crest = sunlight * column.Scattering * Transmission(column.Extinction, .65f + 1.05f * (1 - thinCrest))
            * (2.8f * thinCrest * backlight);
        var bubbles = sunlight * column.Scattering * (.55f * wave.Foam * thinCrest);

        var bottom = Vector3.Zero;
        if (seeBed)
        {
            var bed = position + projected * path;
            var focus = quality && depth < 13 && footprint < .65f && sunlight.LengthSquared() > .0001f
                ? CausticFocus(bed, sunInWater, depth / sunDown, footprint, column.AirToWater)
                : 1f;
            var sunOnBed = sunlight * (.67f * sunDown * focus) * sunTransmission;
            var skyOnBed = column.Skylight * viewTransmission * Transmission(column.Extinction, depth * 1.35f);
            bottom = SandAlbedo(bed, footprint, ocean, tints.Sand, -sunInWater) * (skyOnBed + sunOnBed)
                * ((1 - Smooth(35, 56, ocean.Depth)) * Smooth(.08f, .18f, -refracted.Y));
        }
        return tints.Water * (ambient + direct + crest + bubbles) + bottom;
    }

    private static float SeabedDepth(Vector2 point, StudioOcean ocean)
    {
        var channel = .70f * Noise(point * .068f + new Vector2(9.4f, 4.1f)) + .30f * Noise(point * .19f - new Vector2(5.6f));
        var (stone, height) = BedStone(point, ocean.Seed);
        var cap = Math.Clamp(1 - stone.LengthSquared(), 0, 1);
        return MathF.Max(.25f, ocean.Depth * (1 + (channel - .5f) * (1.34f * ocean.SeabedRelief)) -
            ocean.SeabedRelief * height * cap * cap);
    }

    private static Vector3 SandAlbedo(Vector2 point, float footprint, StudioOcean ocean, Vector3 tint, Vector3 directionToSun)
    {
        var detail = .45f * Noise(point * .27f) + .55f * Noise(point * .66f + new Vector2(13.5f, -3.8f));
        var reef = Smooth(.56f, .76f, detail) * ocean.SeabedRelief;
        var ripple = MathF.Sin(Vector2.Dot(point, new Vector2(3.3f, 5.1f)) + 4.1f * detail);
        var sand = (.78f + .25f * detail) * (1 + ripple * .10f * (1 - Smooth(.09f, .68f, footprint)));
        var material = tint * sand * Vector3.Lerp(Vector3.One, new Vector3(.42f, .52f, .47f), reef);
        if (ocean.SeabedRelief == 0) return material;
        var (stone, height) = BedStone(point, ocean.Seed);
        var patch = height > 0 ? ocean.SeabedRelief * (1 - Smooth(.69f, 1.03f, stone.LengthSquared())) : 0;
        var stoneNormal = Vector3.Normalize(new Vector3(stone.X * 2.2f * height, 1, stone.Y * 2.2f * height));
        var rockShade = .38f + .73f * Math.Clamp(Vector3.Dot(stoneNormal, directionToSun), 0, 1);
        return Vector3.Lerp(material, tint * new Vector3(.25f, .31f, .29f) * rockShade, patch);
    }

    private static (Vector2 Radial, float Height) BedStone(Vector2 point, int seed)
    {
        var grid = point / 2.85f;
        var cell = new Vector2(MathF.Floor(grid.X), MathF.Floor(grid.Y));
        var x = (int)cell.X;
        var z = (int)cell.Y;
        var key = unchecked((uint)x * 0x85ebca6bu ^ (uint)z * 0xc2b2ae35u ^ (uint)seed * 0x27d4eb2du);
        var size = (OceanHash(key) >> 8) * (1f / 16777216);
        var jitter = new Vector2(OceanHash(key ^ 0xafeu), OceanHash(key ^ 0xb37u)) * (1f / 4294967296);
        var center = new Vector2(.50f) + (jitter - new Vector2(.50f)) * .26f;
        var radial = (grid - cell - center) * new Vector2(1, 1.16f) / Lerp(.16f, .33f, size);
        return (radial, size > .20f ? Lerp(.21f, .83f, size) : 0);
    }

    private static uint OceanHash(uint value)
    {
        value = unchecked((value ^ (value >> 16)) * 0x7feb352du);
        value = unchecked((value ^ (value >> 15)) * 0x846ca68bu);
        return value ^ (value >> 16);
    }

    private float CausticFocus(Vector2 bed, Vector3 sunlightRay, float path, float footprint, float indexRatio)
    {
        const float span = .28f;
        var entry = bed - new Vector2(sunlightRay.X, sunlightRay.Z) * path;
        var slope = _waves.Sample(entry.X, entry.Y, .22f).Slope;
        var east = _waves.Sample(entry.X + span, entry.Y, .22f).Slope - slope;
        var south = _waves.Sample(entry.X, entry.Y + span, .22f).Slope - slope;
        var propagation = (1 - indexRatio) * path / span;
        var area = (1 + propagation * east.X) * (1 + propagation * south.Y) - propagation * propagation * east.Y * south.X;
        return Lerp(1, 1 / MathF.Max(.45f, MathF.Abs(area)), .7f * (1 - Smooth(.12f, .65f, footprint)));
    }

    private static Vector3 Transmission(Vector3 extinction, float distance) =>
        new(MathF.Exp(-extinction.X * distance), MathF.Exp(-extinction.Y * distance), MathF.Exp(-extinction.Z * distance));

    private static float Fresnel(float normalDotEye, float roughness, float indexRatio)
    {
        var normalReflection = (1 - indexRatio) / (1 + indexRatio);
        var waterReflectance = normalReflection * normalReflection;
        var mu = Math.Clamp(normalDotEye, 0, 1);
        return waterReflectance + (1 - waterReflectance) * MathF.Pow(1 - mu, 5 * MathF.Exp(-2.69f * roughness))
            / (1 + 22.7f * roughness * MathF.Sqrt(roughness));
    }

    private static float SmithBeckmann(float cosine, float roughness)
    {
        cosine = Math.Clamp(cosine, .001f, 1);
        var a = cosine / MathF.Max(.00001f, roughness * MathF.Sqrt(1 - cosine * cosine));
        if (a >= 1.6f)
            return 0;
        float a2 = a * a;
        return (1 - 1.259f * a + .396f * a2) / (3.535f * a + 2.181f * a2);
    }

    private static float Beckmann(float normalDotHalf, float roughness)
    {
        float cosine = Math.Clamp(normalDotHalf, .001f, 1);
        float c2 = cosine * cosine;
        float a2 = roughness * roughness;
        return MathF.Exp((c2 - 1) / (a2 * c2)) / (MathF.PI * a2 * c2 * c2);
    }

    private readonly struct OceanSky
    {
        private readonly Vector3 _horizon;
        private readonly Vector3 _zenith;
        private readonly Vector3 _sun;
        private readonly Vector3 _sunTint;
        private readonly float _coverage;
        private readonly float _sunIntensity;
        private readonly StudioVolumetricRenderer? _volume;

        public OceanSky(StudioSky settings, StudioOcean ocean, StudioAtmosphereSun sun, StudioVolumetricRenderer? volume)
        {
            _horizon = StudioOceanGpu.Linear(settings.HorizonColor);
            _zenith = StudioOceanGpu.Linear(settings.TopColor);
            _sun = sun.Direction;
            _sunTint = sun.Color;
            _coverage = StudioVolumetricField.HasClouds(settings.Volumetrics) ? 0 : ocean.CloudCoverage;
            _sunIntensity = sun.Intensity;
            _volume = volume;
        }

        internal Vector3 Reflection(Vector3 ray, bool detailed)
        {
            var color = Color(ray, detailed, sunDisk: false);
            return _volume?.ReflectClouds(ray, color) ?? color;
        }

        public Vector3 Color(Vector3 ray, bool clouds, bool sunDisk = true)
        {
            float elevation = MathF.Max(ray.Y, 0);
            float atmosphere = Smooth(.012f, .76f, MathF.Sqrt(elevation));
            var color = Vector3.Lerp(_horizon, _zenith, atmosphere);
            if (clouds && elevation > .022f && _coverage > 0)
            {
                var projection = new Vector2(ray.X, ray.Z) * (1.8f / (elevation + .16f)) + new Vector2(-2.7f, 5.3f);
                var cloud = .61f * Noise(projection * 1.9f) + .26f * Noise(projection * 4.9f)
                    + .13f * Noise(projection * 11.7f);
                var threshold = Lerp(.69f, .29f, _coverage);
                var coverage = Smooth(threshold - .025f, threshold + .23f, cloud) * Smooth(.025f, .18f, elevation);
                color = Vector3.Lerp(color, new Vector3(.66f, .73f, .81f), coverage * .9f);
            }
            float sunFacing = Math.Clamp(Vector3.Dot(ray, _sun), 0, 1);
            var haze = MathF.Pow(sunFacing, 38) * .21f;
            var disk = sunDisk ? Smooth(.99925f, .99984f, sunFacing) : 0;
            return color + _sunTint * ((haze + disk * 2.85f) * _sunIntensity);
        }
    }

    private static float Noise(Vector2 point)
    {
        int x = (int)MathF.Floor(point.X), y = (int)MathF.Floor(point.Y);
        var dx = Smooth(0, 1, point.X - x);
        var dy = Smooth(0, 1, point.Y - y);
        return Lerp(Lerp(Hash(x, y), Hash(x + 1, y), dx), Lerp(Hash(x, y + 1), Hash(x + 1, y + 1), dx), dy);
    }

    private static float Hash(int x, int y)
    {
        uint bits = unchecked((uint)x * 0x9e37_79b1u ^ (uint)y * 0x85eb_ca6bu);
        bits ^= bits >> 16;
        bits = unchecked(bits * 0x7feb_352du);
        bits ^= bits >> 15;
        return (bits & 0xffffff) / 16777215f;
    }

    private static int ToBgra(Vector3 color)
    {
        static int Srgb(float linear)
        {
            var light = MathF.Max(0, linear);
            var mapped = Math.Clamp(1.16f * light / (1 + .32f * light), 0, 1);
            var encoded = mapped <= .0031308f ? 12.92f * mapped : 1.055f * MathF.Pow(mapped, 1f / 2.4f) - .055f;
            return (int)(encoded * 255f + .5f);
        }
        return unchecked((int)0xff000000) | Srgb(color.X) << 16 | Srgb(color.Y) << 8 | Srgb(color.Z);
    }

    private static float Smooth(float start, float end, float value)
    {
        var t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    private static float Radians(float degrees) => degrees * MathF.PI / 180;
}

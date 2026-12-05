using System.Numerics;

namespace ProjectZ.StudioScenes;

/// <summary>Draws the shared FFT ocean in linear light, including its reflected sky, scattering and foam.</summary>
internal sealed class StudioOceanRender
{
    private static readonly Vector3 Up = Vector3.UnitY;
    private const float AirToWater = 1f / 1.333f;
    private static readonly Vector3 Extinction = new(.390f, .115f, .068f);
    private static readonly Vector3 Scattering = new(.013f, .023f, .027f);
    private static readonly Vector3 AmbientLight = new(.14f, .19f, .18f);
    private readonly record struct Tints(Vector3 Water, Vector3 Foam, Vector3 Sand, Vector3 Sun);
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
        var sunInWater = RefractIntoWater(-sun, Up, sun.Y);
        var daylight = Smooth(-.025f, .11f, sun.Y) * source.Intensity;
        var sunlight = tints.Sun * (.34f * daylight * Math.Clamp(sun.Y * 4, 0, 1)
            * (1 - DielectricFresnel(MathF.Abs(sun.Y), MathF.Max(.14f, -sunInWater.Y))));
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
                    ? ShadeWater(ray, eye, sun, sunInWater, sunlight, daylight, sky, footprint, ocean, tints, highQuality)
                    : sky.Color(ray, clouds: true);
                if (volume is not null)
                    light = volume.OceanColor(x, y, water, light);
                _pixels[y * width + x] = !water && !scene.Sky.Enabled ? 0 : ToBgra(light);
            }
        });
        return _pixels;
    }

    private Vector3 ShadeWater(Vector3 ray, Vector3 eye, Vector3 sun, Vector3 sunInWater, Vector3 sunlight, float daylight,
        OceanSky sky, float pixelAngle, StudioOcean ocean, Tints tints, bool highQuality)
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
        var refraction = RefractIntoWater(ray, normal, Vector3.Dot(normal, view));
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
        var fresnel = DielectricFresnel(incidentCosine, Math.Clamp(-Vector3.Dot(normal, refraction), 0, 1));

        // Water/FFTWater.shader by Garrett Gunnell, MIT. Modified for Project-Z.
        // The companion spectral field supplies displacement, slope and determinant-derived foam.
        var sum = sun + view;
        var halfway = sum.LengthSquared() > .000001f ? Vector3.Normalize(sum) : normal;
        var diffuseLight = MathF.Max(0, Vector3.Dot(normal, sun));
        var specularFresnel = Fresnel(Vector3.Dot(halfway, view), surfaceRoughness);
        var masking = 1 / (1 + SmithBeckmann(Vector3.Dot(normal, view), surfaceRoughness)
            + SmithBeckmann(diffuseLight, surfaceRoughness));
        var highlight = MathF.Min(10, specularFresnel * masking * Beckmann(Vector3.Dot(normal, halfway), surfaceRoughness)
            * diffuseLight / (4 * MathF.Max(.015f, sun.Y))) * Smooth(-.03f, .10f, sun.Y);
        var transmitted = TransmittedLight(hit, wave.Height, foam, refraction, sunInWater, sunlight, daylight, ocean.Depth, footprint, tints);
        var reflection = sky.Reflection(new Vector3(reflected.X, MathF.Abs(reflected.Y), reflected.Z), highQuality && footprint < .56f);
        var water = transmitted * (1 - fresnel) + reflection * fresnel + tints.Sun * (highlight * 1.75f * sky.SunIntensity);
        water = Vector3.Lerp(water, tints.Foam * (.76f + .34f * diffuseLight), foamCoverage * .93f);
        float fog = 1 - MathF.Exp(-distance * .00308f * ocean.Haze);
        return Vector3.Lerp(water, sky.Color(ray, clouds: false), fog);
    }

    private static Vector3 RefractIntoWater(Vector3 incident, Vector3 normal, float cosine)
    {
        var refractedCosine = MathF.Sqrt(MathF.Max(0, 1 - AirToWater * AirToWater * (1 - cosine * cosine)));
        return AirToWater * incident + (AirToWater * cosine - refractedCosine) * normal;
    }

    private static float DielectricFresnel(float incidentCosine, float refractedCosine)
    {
        var perpendicular = (AirToWater * incidentCosine - refractedCosine) / (AirToWater * incidentCosine + refractedCosine);
        var parallel = (incidentCosine - AirToWater * refractedCosine) / (incidentCosine + AirToWater * refractedCosine);
        return .5f * (perpendicular * perpendicular + parallel * parallel);
    }

    private static Vector3 TransmittedLight(Vector3 hit, float waveHeight, float foam, Vector3 refracted,
        Vector3 sunInWater, Vector3 sunlight, float daylight, float meanDepth, float footprint, Tints tints)
    {
        var depth = MathF.Max(.12f, meanDepth + waveHeight);
        var viewDown = MathF.Max(.14f, -refracted.Y);
        var sunDown = MathF.Max(.14f, -sunInWater.Y);
        var path = depth / viewDown;
        // At each point on the view ray, sunlight travels a second slanted path into the water.
        var sunExtinction = Extinction * (1 + viewDown / sunDown);
        var cosine = Math.Clamp(Vector3.Dot(refracted, -sunInWater), -1, 1);
        const float anisotropy = .76f;
        var phaseBase = 1 + anisotropy * anisotropy - 2 * anisotropy * cosine;
        var phase = MathF.Min(3, (1 - anisotropy * anisotropy) / (phaseBase * MathF.Sqrt(phaseBase)));
        var ambientTransmission = Transmission(Extinction, path);
        var sunTransmission = Transmission(sunExtinction, path);
        var ambient = AmbientLight * Scattering * ((Vector3.One - ambientTransmission) / Extinction);
        var direct = sunlight * Scattering * ((Vector3.One - sunTransmission) / sunExtinction) * (.35f + phase);

        // Breaking crests entrain bubbles into a shallow layer with more scattering than clear water.
        var aeration = foam * Smooth(.03f, .85f, waveHeight) * (1 - Smooth(.40f, 1.50f, footprint));
        var bubbles = new Vector3(.032f, .075f, .092f) * (aeration * (.30f + daylight * (.22f + .38f * phase)));

        var bottom = Vector3.Zero;
        var bedVisibility = 1 - Smooth(8, 32, meanDepth);
        if (bedVisibility > 0)
        {
            var bed = new Vector2(hit.X, hit.Z) + new Vector2(refracted.X, refracted.Z) * path;
            var sand = tints.Sand * Lerp(.74f, 1.23f, Noise(bed * .22f));
            bottom = sand * sunTransmission * (new Vector3(.16f) + sunlight * 1.8f) * bedVisibility;
        }
        return tints.Water * (ambient + direct + bubbles) + bottom;
    }

    private static Vector3 Transmission(Vector3 extinction, float distance) =>
        new(MathF.Exp(-extinction.X * distance), MathF.Exp(-extinction.Y * distance), MathF.Exp(-extinction.Z * distance));

    private static float Fresnel(float normalDotEye, float roughness)
    {
        const float waterReflectance = .020059312f;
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

        internal float SunIntensity => _sunIntensity;

        public OceanSky(StudioSky settings, StudioOcean ocean, StudioAtmosphereSun sun, StudioVolumetricRenderer? volume)
        {
            _horizon = Linear(settings.HorizonColor);
            _zenith = Linear(settings.TopColor);
            _sun = sun.Direction;
            _sunTint = sun.Color;
            _coverage = StudioVolumetricField.HasClouds(settings.Volumetrics) ? 0 : ocean.CloudCoverage;
            _sunIntensity = sun.Intensity;
            _volume = volume;
        }

        internal Vector3 Reflection(Vector3 ray, bool detailed)
        {
            var color = Color(ray, detailed);
            return _volume?.ReflectClouds(ray, color) ?? color;
        }

        public Vector3 Color(Vector3 ray, bool clouds)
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
            var disk = Smooth(.99925f, .99984f, sunFacing);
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

    private static Vector3 Linear(int argb)
    {
        var encoded = new Vector3((argb >>> 16) & 255, (argb >>> 8) & 255, argb & 255) / 255f;
        return encoded * encoded;
    }

    private static int ToBgra(Vector3 color)
    {
        static int Srgb(float linear) => (int)(MathF.Sqrt(Math.Clamp(linear, 0f, 1f)) * 255f + .5f);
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

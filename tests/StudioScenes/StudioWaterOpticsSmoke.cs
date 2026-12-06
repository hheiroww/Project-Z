using System.Text.Json;
using System.Text.Json.Nodes;
using ProjectZ.StudioScenes;

internal static class StudioWaterOpticsSmoke
{
    private const int Width = 384;
    private const int Height = 216;
    private const double Time = 8.25;

    internal static void Run(string directory, Action<string, int[], int, int> savePng)
    {
        Directory.CreateDirectory(directory);
        var coastal = CoastFixture();
        CheckSceneFormats(coastal, directory);
        Capture(coastal, directory, savePng);
        var hardware = CheckRenderer(coastal, software: false);
        var software = CheckRenderer(coastal, software: true);
        File.WriteAllText(Path.Combine(directory, "water-optics-metrics.json"), JsonSerializer.Serialize(
            new { width = Width, height = Height, seconds = Time, hardware, software },
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS physically visible seabed, depth and clarity attenuation, index-dependent refraction, and foam-free volume scattering on CPU and Direct3D.");
    }

    private static StudioScene CoastFixture()
    {
        var scene = StudioScene.CreateOcean();
        scene.Ocean.ApplyOpticsPreset(StudioOceanOpticsPreset.ClearCoast);
        scene.Lighting = null;
        scene.Sky.Volumetrics = null;
        scene.Camera.Pitch = 23;
        scene.Camera.Yaw = 4;
        scene.Camera.FieldOfView = 58;
        scene.Ocean.Seed = 173;
        scene.Ocean.FftResolution = 64;
        scene.Ocean.EyeHeight = 4.2f;
        scene.Ocean.Depth = 3.2f;
        scene.Ocean.WindSpeed = 8.5f;
        scene.Ocean.WaveScale = .72f;
        scene.Ocean.Choppiness = .85f;
        scene.Ocean.Foam = 0;
        scene.Ocean.Spray = 0;
        scene.Ocean.Haze = 0;
        scene.Ocean.CloudCoverage = 0;
        scene.Ocean.SunAzimuth = 47;
        scene.Ocean.SunElevation = 51;
        scene.Ocean.SunIntensity = 1.18f;
        scene.Ocean.WaterColor = unchecked((int)0xffffffff);
        scene.Ocean.SandColor = unchecked((int)0xffc9ad7d);
        scene.Ocean.WaterClarity = .94f;
        scene.Ocean.SeabedRelief = .65f;
        scene.Ocean.SubsurfaceScattering = .8f;
        return scene;
    }

    private static void CheckSceneFormats(StudioScene authored, string directory)
    {
        Require(StudioScene.CreateOcean().Ocean.Depth < 15, "The default ocean no longer presents a viewable coastal water column.");
        var sea = authored.Ocean;
        var presets = sea with { Seed = 471, WindSpeed = 19, SunAzimuth = 71, Foam = .21f };
        var unchanged = presets with { };
        presets.ApplyOpticsPreset(StudioOceanOpticsPreset.DeepOcean);
        var deepDepth = presets.Depth;
        presets.ApplyOpticsPreset(StudioOceanOpticsPreset.ClearCoast);
        Require(presets.Depth < deepDepth && presets.Seed == unchanged.Seed && presets.WindSpeed == unchanged.WindSpeed &&
            presets.SunAzimuth == unchanged.SunAzimuth && presets.Foam == unchanged.Foam,
            "Changing optics presets lost unrelated wind or lighting settings.");

        var path = Path.Combine(directory, "clear-coast.pzscene3d");
        StudioSceneFile.Save(path, authored);
        var loaded = StudioSceneFile.Load(path);
        Require(loaded.Ocean == sea, "Authored optical parameters did not round-trip.");
        var old = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var ocean = old["ocean"]!.AsObject();
        foreach (var field in new[] { "waterClarity", "subsurfaceScattering", "seabedRelief", "refractionIndex" })
            ocean.Remove(field);
        var previous = Path.Combine(directory, "legacy-ocean.pzscene3d");
        File.WriteAllText(previous, old.ToJsonString());
        var restored = StudioSceneFile.Load(previous);
        restored.Validate();
        Require(restored.Camera == authored.Camera && restored.Ocean.Depth == sea.Depth && restored.Ocean.Seed == sea.Seed &&
            restored.Ocean.WaterClarity == .72f && restored.Ocean.SubsurfaceScattering == 1 &&
            restored.Ocean.SeabedRelief == 0 && restored.Ocean.RefractionIndex == 1.333f,
            "Legacy water did not retain its authored camera and depth with backwards-compatible optics defaults.");
        using var renderer = new StudioSceneRender(restored) { UseSoftwareOcean = true };
        var initial = renderer.Render(192, 108, Time, restored, default, default, highQuality: true).ToArray();
        Require(initial.AsSpan().SequenceEqual(renderer.Render(192, 108, Time, restored, default, default, highQuality: true)),
            "An ocean loaded from a legacy scene did not render deterministically.");
    }

    private static object CheckRenderer(StudioScene coast, bool software)
    {
        var backend = software ? "software" : "Direct3D";
        using var renderer = new StudioSceneRender(coast) { UseSoftwareOcean = software };
        int[] Frame(StudioScene scene)
        {
            var frame = renderer.Render(Width, Height, Time, scene, default, default, highQuality: true).ToArray();
            Require(renderer.LastOceanFrameUsedGpu != software, renderer.OceanGpuError ?? $"Wrong backend for {backend} water.");
            return frame;
        }

        var near = coast.Copy();
        near.Ocean.SubsurfaceScattering = 0;
        var openSky = Frame(near);
        var transparentSky = near.Copy();
        transparentSky.Sky.Enabled = false;
        var mask = Frame(transparentSky);
        Require(mask.Count(pixel => pixel == 0) > Width * 2 && mask.Count(pixel => pixel != 0) > Width * Height / 2,
            $"The {backend} fixture no longer spans clear sky and ocean.");
        Require(openSky.Zip(mask).All(pixel => pixel.Second == 0 ||
            (pixel.Second >>> 24) == 255 && pixel.First == pixel.Second),
            $"The {backend} optical surface changed when the sky alpha toggle rendered its mask.");

        var deep = near.Copy();
        deep.Ocean.Depth = 68;
        var murky = near.Copy();
        murky.Ocean.WaterClarity = .02f;
        var lowIndex = near.Copy();
        lowIndex.Ocean.RefractionIndex = 1.30f;
        var highIndex = near.Copy();
        highIndex.Ocean.RefractionIndex = 1.40f;
        var flatBed = near.Copy();
        flatBed.Ocean.SeabedRelief = 0;
        var low = BedSignal(lowIndex, Frame);
        var high = BedSignal(highIndex, Frame);
        var nearSignal = BedSignal(near, Frame);
        var deepSignal = BedSignal(deep, Frame);
        var murkySignal = BedSignal(murky, Frame);
        var shallowBed = NearWaterIndices().Average(i => nearSignal[i]);
        var deepBed = NearWaterIndices().Average(i => Math.Abs(deepSignal[i]));
        var murkyBed = NearWaterIndices().Average(i => murkySignal[i]);
        var refractionPattern = RefractionPattern(low, high);
        var reliefPattern = RefractionPattern(nearSignal, BedSignal(flatBed, Frame));

        var volumeOff = Frame(deep);
        var scattering = deep.Copy();
        scattering.Ocean.SubsurfaceScattering = 2;
        var volumeOn = Frame(scattering);
        var skyChanges = openSky.Zip(volumeOn).Zip(mask).Count(pixel => pixel.Second == 0 && pixel.First.First != pixel.First.Second);
        var darkGain = NearWaterIndices().Average(i => Luminance(volumeOn[i]) - Luminance(volumeOff[i]));
        var greenGain = NearWaterIndices().Average(i => Channel(volumeOn[i], 8) - Channel(volumeOff[i], 8));
        var redGain = NearWaterIndices().Average(i => Channel(volumeOn[i], 16) - Channel(volumeOff[i], 16));
        Console.WriteLine(FormattableString.Invariant(
            $"{backend} bed signal clear {shallowBed:F2}, murky {murkyBed:F2}, deep {deepBed:F2}; refraction detail residual {refractionPattern:F2}, relief {reliefPattern:F2}; submerged light gain {darkGain:F2}, green {greenGain:F2}, red {redGain:F2}; sky changes {skyChanges}."));

        Require(shallowBed >= 10, $"The {backend} clear coast does not reveal the seabed brightly enough.");
        Require(deepBed <= Math.Max(1.0, shallowBed * .15), $"The {backend} deep sea floor did not attenuate.");
        Require(murkyBed < shallowBed * .62, $"The {backend} clarity control did not reduce bottom visibility.");
        Require(refractionPattern >= .5, $"The {backend} refractive index changed color without displacing identifiable seabed detail.");
        Require(reliefPattern >= .5, $"The {backend} seabed relief control did not affect the refracted detail.");
        Require(darkGain >= 3 && greenGain > redGain, $"The {backend} deep water did not scatter visible colored light without foam or spray.");
        Require(skyChanges == 0, $"The {backend} underwater settings changed pixels above the water.");
        return new { shallowBed, deepBed, murkyBed, refractionPattern, reliefPattern, darkGain, greenGain, redGain, skyChanges };
    }

    private static float[] BedSignal(StudioScene settings, Func<StudioScene, int[]> frame)
    {
        var dark = settings.Copy();
        dark.Ocean.SandColor = unchecked((int)0xff181818);
        var a = frame(settings);
        var b = frame(dark);
        return a.Zip(b, (bright, dim) => Luminance(bright) - Luminance(dim)).ToArray();
    }

    // Removing the local low-frequency brightness and normalizing the two contrasts distinguishes
    // the movement of substrata details from global changes in absorption or Fresnel reflection.
    private static double RefractionPattern(float[] low, float[] high)
    {
        var lowDetail = NearWaterIndices().Select(i => LocalDetail(low, i)).ToArray();
        var highDetail = NearWaterIndices().Select(i => LocalDetail(high, i)).ToArray();
        var lowPower = lowDetail.Average(value => value * value);
        var highPower = highDetail.Average(value => value * value);
        if (Math.Min(lowPower, highPower) < .01)
            return 0;
        var contrast = Math.Sqrt(lowPower / highPower);
        return Math.Sqrt(lowDetail.Zip(highDetail, (a, b) => (a - b * contrast) * (a - b * contrast)).Average());
    }

    private static float LocalDetail(float[] values, int i) => values[i] -
        (values[i - 2] + values[i + 2] + values[i - 2 * Width] + values[i + 2 * Width]) * .25f;

    private static IEnumerable<int> NearWaterIndices()
    {
        for (var y = Height * 3 / 5; y < Height * 9 / 10; y += 2)
        for (var x = Width / 6; x < Width * 5 / 6; x += 2)
            yield return y * Width + x;
    }

    private static int Channel(int pixel, int shift) => pixel >> shift & 255;
    private static float Luminance(int pixel) => Channel(pixel, 16) * .2126f + Channel(pixel, 8) * .7152f + Channel(pixel, 0) * .0722f;

    private static void Capture(StudioScene coast, string directory, Action<string, int[], int, int> savePng)
    {
        using var renderer = new StudioSceneRender(coast);
        var murky = coast.Copy();
        murky.Ocean.WaterClarity = .02f;
        var deep = coast.Copy();
        deep.Ocean.ApplyOpticsPreset(StudioOceanOpticsPreset.DeepOcean);
        deep.Camera.Pitch = 12;
        deep.Ocean.SunElevation = 23;
        deep.Ocean.SunAzimuth = 30;
        deep.Ocean.SubsurfaceScattering = 2;
        var opaque = deep.Copy();
        opaque.Ocean.SubsurfaceScattering = 0;

        CaptureScene("factory-default-ocean", StudioScene.CreateOcean(), 1920, 1080);
        CaptureScene("clear-coast", coast, 1920, 1080);
        CaptureScene("low-clarity-same-coast", murky, 960, 540);
        CaptureScene("deep-water-volume-light", deep, 1920, 1080);
        CaptureScene("deep-water-without-volume-light", opaque, 960, 540);

        void CaptureScene(string name, StudioScene scene, int width, int height)
        {
            var pixels = renderer.Render(width, height, Time, scene, default, default, highQuality: true).ToArray();
            Require(renderer.LastOceanFrameUsedGpu, renderer.OceanGpuError ?? "The water capture did not use Direct3D.");
            savePng(Path.Combine(directory, name + ".png"), pixels, width, height);
            StudioSceneFile.Save(Path.Combine(directory, name + ".pzscene3d"), scene);
        }
    }

    private static void Require(bool result, string problem)
    {
        if (!result)
            throw new InvalidOperationException(problem);
    }
}

using System.Diagnostics;
using ProjectZ.StudioScenes;

internal static class StudioLightingSmoke
{
    internal const int PreviewWidth = 960;
    internal const int PreviewHeight = 540;

    internal static int[] Run(string output, string? materials = null)
    {
        var scene = StudioScene.CreateLandscape();
        scene.Camera = new StudioCamera { X = 1.35f, Y = 1.09f, Z = 3.0f, FreeMovement = true,
            Yaw = 21, Pitch = 17, FieldOfView = 46 };
        scene.Sky = new StudioSky { Enabled = true, TopColor = unchecked((int)0xff31577e),
            HorizonColor = unchecked((int)0xffd0b5a2) };
        scene.Terrain = new StudioTerrain
        {
            Endless = true, Grid = 105, Frequency = 1.28f, Seed = 457, Relief = .75f, Ridge = .31f, WaterLevel = .37f,
            Material = new StudioTerrainMaterial { TextureResolution = materials is null ? 128 : 384, SandAltitude = .24f, GrassAltitude = .79f,
                RockSlope = .71f, Detail = new() },
            Foliage = new StudioTerrainFoliage { TreeDensity = .62f, TreeSize = .79f, GrassCoverage = .48f, RockDensity = .4f }
        };
        var lighting = scene.Lighting!;
        lighting.AmbientStrength = .16f;
        lighting.Reflections = .81f;
        lighting.BounceStrength = .53f;
        lighting.DirectionalLights[0].Elevation = 23;
        lighting.DirectionalLights[0].Heading = -59;
        lighting.DirectionalLights[0].Intensity = 1.58f;
        lighting.DirectionalLights.Add(new StudioDirectionalLight { Slot = 3, Name = "Cool fill", Heading = 83,
            Elevation = 58, Color = unchecked((int)0xff9bbfff), Intensity = .23f, CastShadows = false });
        Directory.CreateDirectory(output);
        var path = Path.Combine(output, "lighting-fixture.pzscene3d");
        StudioSceneFile.Save(path, scene);
        var loaded = StudioSceneFile.Load(path);
        Require(loaded.Lighting == lighting && loaded.Lighting!.GetHashCode() == lighting.GetHashCode() &&
                loaded.Lighting.DirectionalLights.Select(light => light.Slot).SequenceEqual(new[] { 1, 3 }),
            "Lighting did not round-trip with stable directional slots.");
        var copy = scene.Copy();
        copy.Lighting!.DirectionalLights[0].Intensity = .1f;
        Require(lighting.DirectionalLights[0].Intensity == 1.58f && lighting.DirectionalLights[1].Slot == 3,
            "A copied scene leaked a light edit into its source.");
        copy.Lighting.DirectionalLights[1].Slot = 1;
        try
        {
            copy.Validate();
            throw new InvalidOperationException("Duplicate directional light slots were accepted.");
        }
        catch (InvalidDataException) { }

        const int width = 400, height = 225;
        using var renderer = new StudioSceneRender(scene, null, null, materials);
        var full = renderer.CopyFrame(width, height, 1.5, scene);
        Require(full.AsSpan().SequenceEqual(renderer.Render(width, height, 1.5, scene)),
            "The same scene time did not reproduce identical traced lighting.");
        var withoutRays = scene.Copy();
        withoutRays.Lighting!.RayQuality = StudioRayQuality.Disabled;
        var direct = renderer.CopyFrame(width, height, 1.5, withoutRays);
        Require(Difference(full, direct) > 1000, "The secondary-ray controls did not affect the rendered scene.");
        var sun = lighting.DirectionalLights[0];
        sun.Enabled = false;
        var darker = renderer.CopyFrame(width, height, 1.5, scene);
        Require(darker.Select(Intensity).Sum() < full.Select(Intensity).Sum() * .97,
            "Disabling the directional key did not reduce direct illumination.");
        sun.Enabled = true;
        sun.Heading += 101;
        Require(Difference(full, renderer.CopyFrame(width, height, 1.5, scene)) > 1300,
            "Changing light heading kept a stale cached terrain or unchanged illumination.");
        sun.Heading -= 101;
        Require(full.AsSpan().SequenceEqual(renderer.Render(width, height, 1.5, scene)),
            "Restoring the directional key did not restore its deterministic render.");

        _ = renderer.Render(PreviewWidth, PreviewHeight, 1.5, scene);
        var samples = Measure(renderer, scene);
        var directSamples = Measure(renderer, withoutRays);
        Console.WriteLine(FormattableString.Invariant(
            $"PASS directional light edits, serialization and secondary rays. 960×540 rays p50 {Percentile(samples, .5):F2} ms, p95 {Percentile(samples, .95):F2} ms; direct only p50 {Percentile(directSamples, .5):F2} ms, p95 {Percentile(directSamples, .95):F2} ms."));
        return renderer.CopyFrame(PreviewWidth, PreviewHeight, 1.5, scene);
    }

    private static double[] Measure(StudioSceneRender renderer, StudioScene settings)
    {
        _ = renderer.Render(PreviewWidth, PreviewHeight, 1.5, settings);
        var samples = new double[60];
        for (var frame = 0; frame < samples.Length; frame++)
        {
            var start = Stopwatch.GetTimestamp();
            _ = renderer.Render(PreviewWidth, PreviewHeight, 1.5 + frame / 60d, settings);
            samples[frame] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        Array.Sort(samples);
        return samples;
    }

    private static double Percentile(double[] ordered, double fraction) =>
        ordered[(int)Math.Ceiling(ordered.Length * fraction) - 1];

    private static int Difference(int[] before, int[] after) => before.Zip(after).Count(pixel => pixel.First != pixel.Second);
    private static double Intensity(int pixel) => ((pixel >> 16) & 255) * .2126 + ((pixel >> 8) & 255) * .7152 + (pixel & 255) * .0722;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

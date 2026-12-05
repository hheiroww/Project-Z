using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using ProjectZ.StudioScenes;

internal static class StudioVolumetricSmoke
{
    internal static void Run(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var sea = StudioScene.CreateOcean();
        sea.Camera.Pitch = -2;
        sea.Camera.Yaw = 6;
        sea.Ocean.SunAzimuth = 22;
        sea.Ocean.SunElevation = 12;
        sea.Ocean.SunIntensity = 1.12f;
        sea.Ocean.Spray = 0;
        sea.Sky.Volumetrics = new() { Coverage = .54f, Density = .88f, CloudScale = .83f, WindSpeed = .45f, ShaftStrength = 1.05f };
        CheckVolume(sea);

        var path = Path.Combine(outputDirectory, "volumetric-fixture.pzscene3d");
        StudioSceneFile.Save(path, sea);
        var loaded = StudioSceneFile.Load(path);
        Require(loaded.Sky.Volumetrics == sea.Sky.Volumetrics, "Could not restore authored volume settings.");
        loaded.Sky.Volumetrics!.Density = .21f;
        Require(loaded.Sky.Volumetrics.Density != sea.Sky.Volumetrics!.Density, "The volume copy shares mutable settings.");

        CheckOcean(sea, outputDirectory);
        var terrain = StudioScene.CreateLandscape();
        terrain.Lighting = null;
        terrain.Camera = new StudioCamera { X = 1.35f, Y = 1.09f, Z = 3, FreeMovement = true,
            Yaw = 21, Pitch = 12, FieldOfView = 53 };
        terrain.Terrain.Endless = true;
        terrain.Terrain.Grid = 105;
        terrain.Terrain.Seed = 457;
        terrain.Terrain.Frequency = 1.28f;
        terrain.Sky.TopColor = unchecked((int)0xff326391);
        terrain.Sky.HorizonColor = unchecked((int)0xff9bbad0);
        terrain.Sky.Volumetrics = sea.Sky.Volumetrics with { SunElevation = 14.5f, SunAzimuth = 26, SunIntensity = 1.08f };
        var materials = Environment.GetEnvironmentVariable("PROJECTZ_VOLUMETRIC_SMOKE_MATERIALS");
        using var terrainRenderer = new StudioSceneRender(terrain, null, null, materials);
        var landscape = terrainRenderer.Render(960, 540, 9, terrain, default, default, highQuality: true).ToArray();
        SavePng(Path.Combine(outputDirectory, "cloud-landscape-cpu.png"), landscape, 960, 540);
        Console.WriteLine("PASS cloud serialization, deterministic advection, opaque scene depth, GPU ocean atmosphere and software ocean atmosphere.");
    }

    private static void CheckVolume(StudioScene sea)
    {
        var same = new StudioVolumetricField(sea, 3, false);
        var repeated = new StudioVolumetricField(sea, 3, false);
        var moved = new StudioVolumetricField(sea, 17, false);
        var noShafts = sea.Copy();
        noShafts.Sky.Volumetrics!.LightShaftsEnabled = false;
        var unlit = new StudioVolumetricField(noShafts, 3, false);
        var eye = new Vector3(0, .025f, 0);
        var directions = Enumerable.Range(0, 52)
            .Select(index => Vector3.Normalize(new((index - 26) * .024f, .19f, -1))).ToArray();
        var transport = directions.Select(ray => same.Trace(eye, ray, 140)).ToArray();
        Require(directions.Select(ray => repeated.Trace(eye, ray, 140)).SequenceEqual(transport),
            "Same-seed volume samples at the same scene time were not deterministic.");
        Require(directions.Select(ray => moved.Trace(eye, ray, 140)).Zip(transport).Count(pair => pair.First != pair.Second) > 15,
            "Scene time did not move the world-space cloud field.");
        Require(transport.Any(sample => sample.W < .75f) && transport.Any(sample => sample.W > .90f),
            "The cloud field did not include both covered and clear rays.");
        Require(directions.Select(ray => unlit.Trace(eye, ray, 140)).Zip(transport).Count(pair => pair.First != pair.Second) > 15,
            "The shaft control did not affect sunlight scattered below the clouds.");
        Require(directions.All(ray => unlit.Trace(eye, ray, .5f) == new Vector4(0, 0, 0, 1)),
            "A distant cloud showed through opaque foreground depth.");
    }

    private static void CheckOcean(StudioScene ocean, string output)
    {
        const int width = 256, height = 144;
        var clear = ocean.Copy();
        clear.Sky.Volumetrics = null;
        clear.Ocean.CloudCoverage = 0;
        ocean.Ocean.CloudCoverage = 0;
        var transparent = ocean.Copy();
        transparent.Sky.Enabled = false;
        var mask = CheckOceanRenderer(ocean, clear, transparent, width, height, software: false);
        Require(mask.Count(pixel => pixel == 0) > width * height / 4,
            "Volumetric composition stopped honoring the transparent ocean sky.");
        _ = CheckOceanRenderer(ocean, clear, transparent, width, height, software: true);
        using var preview = new StudioSceneRender(ocean);
        var sky = preview.Render(1280, 720, 8.25, ocean, default, default, highQuality: true);
        Require(preview.LastOceanFrameUsedGpu, preview.OceanGpuError ?? "The sky capture did not use the GPU.");
        SavePng(Path.Combine(output, "cloud-ocean-gpu.png"), sky.ToArray(), 1280, 720);
    }

    private static int[] CheckOceanRenderer(StudioScene ocean, StudioScene clear, StudioScene transparent, int width, int height, bool software)
    {
        using var renderer = new StudioSceneRender(ocean) { UseSoftwareOcean = software };
        const double time = 8.25;
        var clouds = renderer.Render(width, height, time, ocean, default, default, highQuality: true).ToArray();
        Require(renderer.LastOceanFrameUsedGpu != software,
            renderer.OceanGpuError ?? "The ocean atmosphere rendered on an unexpected backend.");
        var unclouded = renderer.Render(width, height, time, clear, default, default, highQuality: true).ToArray();
        var mask = renderer.Render(width, height, time, transparent, default, default, highQuality: true).ToArray();
        var changedSky = clouds.Zip(unclouded).Zip(mask).Count(pair => pair.Second == 0 && pair.First.First != pair.First.Second);
        Require(changedSky > width * height / 9, "The clouds did not visibly affect the open sky.");
        return mask;
    }

    private static void SavePng(string output, int[] pixels, int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            for (var row = 0; row < height; row++)
                Marshal.Copy(pixels, row * width, data.Scan0 + row * data.Stride, width);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        bitmap.Save(output, ImageFormat.Png);
    }

    private static void Require(bool value, string message)
    {
        if (!value)
            throw new InvalidOperationException(message);
    }
}

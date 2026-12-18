using System.IO;
using ProjectZ.ShaderEditor;

internal static class GeneratorChecks
{
    public static void Run()
    {
        string[] targets = ["Zoom", "Distortion", "Glow", "Scale", "Exposure", "Rotation", "Hue",
            "ParticleBrightness", "Shimmer", "WaveAmplitude", "Speed", "Density"];
        var generators = ShaderPresets.All.Where(ShaderPresets.IsGenerator).ToArray();
        Check(generators.Length == 20 && ShaderPresets.All.Any(p => p.Id == "drifting-nebula"), "generator catalog and legacy nebula");
        foreach (var preset in generators)
        {
            var document = preset.CreateDocument();
            var parameters = ShaderGenerator.GetVideoAutomationParameters(document);
            var names = parameters.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Check(parameters.Length <= ShaderDocument.MaximumAutomationParameters && targets.All(names.Contains), preset.Name + " automation targets");
            Check(names.Contains("LoopSeconds") && names.Contains("BeatDrive") && names.Count(n => n.EndsWith("Phase")) == 1,
                preset.Name + " unique musical phase target");
            foreach (var p in parameters)
            {
                var node = document.Nodes.Single(n => n.Id == p.NodeId);
                var field = ShaderNodes.Get(node.Kind).Parameters[p.ParameterIndex];
                Check(field.Minimum <= p.DefaultValue && p.DefaultValue <= field.Maximum &&
                    (field.Choices.Length == 0 || field.Choices.Length == field.Maximum + 1), preset.Name + " parameter range");
            }
            var source = ShaderGenerator.GenerateVideoShader(document);
            Check(ShaderGenerator.UsesAudio(document) &&
                source.Contains("ProjectZVideoAutomation : register(b1)") && source.Contains("ProjectZVideoAudio : register(b2)") &&
                source.Contains("ProjectZAudio[474]") && source.Contains("PzLoop") && source.Contains("ProjectZGas : register(t1)") == (preset.Id == "nebula-simulator"),
                preset.Name + " independent video inputs");
        }

        var legacy = ShaderDocument.Create();
        Check(!ShaderGenerator.UsesAudio(legacy) && !ShaderGenerator.GenerateVideoShader(legacy).Contains("ProjectZAudio"),
            "non-audio graph has no audio binding");
        foreach (var kind in new[] { "PzGeneratorNebula", "PzAudioSpectrum" })
        {
            var material = SurfaceMaterials.CreatePreset("clear-water");
            material.Nodes.Add(ShaderNodes.Create(kind, 0, 0));
            try { material.Validate(); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException($"Material graph unexpectedly accepted {kind}.");
        }
        var silence = new ShaderAudioFrame();
        var demo = ShaderAudioFrame.CreateDemo(1.375);
        Check(ShaderAudioFrame.FloatCount == 1896 && silence.Values.All(v => v == 0) &&
            demo.Values.All(float.IsFinite) && demo.Values.Take(ShaderAudioFrame.MotionOffset).All(v => Math.Abs(v) <= 1) &&
            demo.Values[ShaderAudioFrame.MotionOffset] > ShaderAudioFrame.CreateDemo(1).Values[ShaderAudioFrame.MotionOffset] &&
            demo.Values[^3] is >= 0 and <= 1 && demo.Values[^1] is >= 0 and <= 1 &&
            demo.Values.SequenceEqual(ShaderAudioFrame.CreateDemo(1.375).Values) &&
            demo.Values.AsSpan(ShaderAudioFrame.HistoryOffset, 96).SequenceEqual(demo.Values.AsSpan(ShaderAudioFrame.SpectrumOffset, 96)),
            "audio layout, silence, deterministic editor signal and newest spectrum");
        CheckPhysics(generators.Single(p => p.Id == "nebula-simulator").CreateDocument());
        Console.WriteLine("PASS generator controls, independent audio inputs and reproducible Nebula physics.");
    }

    private static void CheckPhysics(ShaderDocument document)
    {
        var render = document.Nodes.Single(node => node.Kind == "PzNebulaRender");
        Check(render.Values[0] == 1, "volumetric default");
        var stream = Guid.NewGuid().ToString("N");
        var other = Guid.NewGuid().ToString("N");
        try
        {
            foreach (var mode in new[] { 0, 1 })
            {
                render.Values[0] = mode;
                Check(NebulaSimulation.Render(document.ToJson(), null, 0, stream, null, null) is null, "stateless modes skip gas");
            }
            render.Values[0] = 2;
            var graph = document.ToJson();
            var frame = new ShaderAudioFrame();
            float[] Audio(double time) { frame.FillDemo(time); return frame.Values; }
            float[] At(string id, double t) => NebulaSimulation.Render(graph, null, t, id, null, Audio)!;
            var initial = At(stream, 0);
            var end = At(stream, 2.5);
            var rewind = At(stream, 2.1);
            Check(end.Length == NebulaSimulation.Size * NebulaSimulation.Size * 4 && end.All(float.IsFinite) &&
                !initial.SequenceEqual(end) && !end.SequenceEqual(rewind), "evolving gas density and velocity");
            Check(rewind.SequenceEqual(At(other, 2.1)) && end.SequenceEqual(At(stream, 2.5)) &&
                initial.SequenceEqual(At(stream, 0)), "checkpoint rewind, replay and restart");
            NebulaSimulation.Release(other);
            var silent = NebulaSimulation.Render(graph, null, 2.1, other, null, null)!;
            Check(!silent.SequenceEqual(rewind), "audio changes physical forces");
            var slots = ShaderGenerator.GetVideoAutomationParameters(document);
            var values = slots.Select(p => (float)p.DefaultValue).ToArray();
            values[slots.Single(p => p.Name == "Injection").Slot] = 0;
            NebulaSimulation.Release(other);
            var noInjection = NebulaSimulation.Render(graph, values, 2.1, other, _ => values, null)!;
            Check(!silent.SequenceEqual(noInjection), "automation changes physical forces");
        }
        finally
        {
            NebulaSimulation.Release(stream);
            NebulaSimulation.Release(other);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Generator regression: " + message);
    }
}

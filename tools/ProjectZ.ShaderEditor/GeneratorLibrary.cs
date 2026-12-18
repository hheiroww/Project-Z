using System.Text;
using static ProjectZ.ShaderEditor.ShaderValueType;

namespace ProjectZ.ShaderEditor;

/// <summary>Built-in graph kernels. Only reachable, compiled-in resources are emitted into the host effect.</summary>
internal static class GeneratorLibrary
{
    private sealed record Group(string Kind, string Label, ShaderParameter[] Fields);
    private sealed record Recipe(string Id, string Title, string Kernel, string Description,
        int Cool, int Warm, int Seed, Group? Design = null, bool Visualizer = false)
    {
        public string Kind => "PzGenerator" + Kernel;
        public Group[] Controls
        {
            get
            {
                var drive = G(Kernel + "Accent", "Beat motion", P(Accent(Kernel).Name, 0, -65536, 65536));
                return Design is null ? [.. Shared, .. Nebula, drive] : [.. Shared, Design, drive];
            }
        }
    }

    private static ShaderParameter P(string name, double value, double min = 0, double max = 1, double step = .01) =>
        new(name, value) { Minimum = min, Maximum = max, Step = step };

    private static ShaderParameter Choice(string name, int value, params string[] labels) =>
        P(name, value, 0, labels.Length - 1, 1) with { Choices = labels };

    private static Group G(string kind, string name, params ShaderParameter[] values) =>
        new("Pz" + kind, name, values.Select(p => p with { Group = name }).ToArray());

    private static readonly Group[] Shared =
    [
        G("Framing", "Framing", P("Zoom", 1, .2, 4), P("Rotation", 0, -360, 360, 1), P("Scale", 1, .2, 4), P("Distortion", .12, 0, 2)),
        G("Lighting", "Light and color", P("Exposure", 1.18, 0, 4), P("Hue", 0, -180, 180, 1), P("Glow", .8, 0, 3), P("ParticleBrightness", 1, 0, 3)),
        G("Motion", "Motion", P("Speed", 1, 0, 4), P("Density", 1, 0, 3), P("Shimmer", .55, 0, 2), P("WaveAmplitude", 1, 0, 3)),
        G("Response", "Audio response", P("BassSensitivity", .84, 0, 3), P("MidSensitivity", .75, 0, 3), P("TrebleSensitivity", .64, 0, 3), P("OnsetSensitivity", .8, 0, 3)),
        G("Finish", "Output", Choice("Composite", 0, "Standalone", "Overlay", "Transparent"), P("Opacity", 1), P("Seed", 7, 0, 65535, 1), P("Detail", .72)),
        G("Cycle", "Loop and rhythm", P("LoopSeconds", 16, 1, 120, .1), P("Flow", 1, 0, 2), P("PaletteDrift", .65, 0, 2), P("BeatDrive", 1, 0, 2))
    ];

    private static readonly Group[] Nebula =
    [
        G("NebulaRender", "Nebula rendering", Choice("Mode", 1, "2D Parallax", "Volumetric", "Physics Simulation"),
            Choice("Quality", 1, "Draft", "Balanced", "High", "Ultra"), P("Turbulence", .76, 0, 2), P("Emission", 1.6, 0, 5)),
        G("NebulaCamera", "Camera position", P("CameraX", 0, -20, 20), P("CameraY", 0, -20, 20), P("CameraZ", 0, -20, 20), P("FOV", 65, 15, 125, 1)),
        G("NebulaTravel", "Camera motion", P("Yaw", 0, -360, 360, 1), P("Pitch", 0, -180, 180, 1), P("Orbit", .04, -2, 2), P("Flight", .15, -3, 3)),
        G("NebulaOptics", "Stars and dust", P("Absorption", 1.34, 0, 5), P("StarAmount", .55, 0, 2), P("DustAmount", .4, 0, 2), P("DustBrightness", .6, 0, 3)),
        G("NebulaForces", "Gas injection", P("Injection", .9, 0, 4), P("VelocityX", .28, -2, 2), P("VelocityY", -.26, -2, 2), P("Vorticity", .83, 0, 3)),
        G("NebulaFlow", "Gas dynamics", P("Buoyancy", .52, -2, 2), P("Dissipation", .22, 0, 2), P("Drag", .35, 0, 2), P("Diffusion", .1))
    ];

    private static readonly Recipe[] Recipes =
    [
        new("nebula-simulator", "Nebula Simulator", "Nebula", "Fly through luminous gas and star dust. Choose 2D parallax, a ray-marched volume, or an evolving fluid simulation.", 0x3155FF, 0xFF7D83, 41),
        new("spectral-tunnel", "Spectral Tunnel", "Tunnel", "Fly through a receding tunnel of spectral ridges. Every ring reads a different slice of recent audio.", 0x00C8FF, 0xFB327F, 29,
            G("TunnelShape", "Tunnel shape", P("Depth", 1, .2, 3), P("Twist", .7, -3, 3), P("Spokes", 24, 4, 96, 1), P("RimWidth", .026, .005, .12, .001)), true),
        new("octave-skyline", "Octave Skyline", "Skyline", "A late-night city of equalizer towers, illuminated windows and rippled reflections.", 0x297FFF, 0xFFB132, 83,
            G("City", "Architecture", P("Towers", 36, 8, 96, 1), P("Windows", 19, 5, 48, 1), P("River", .26, .05, .45), P("Reflection", .65)), true),
        new("stereo-vectorscope", "Stereo Vectorscope", "Scope", "A calibrated phosphor trace plots signed left and right audio samples against each other.", 0x16FF9D, 0xF7FFC2, 5,
            G("Scope", "Phosphor", P("Gain", 1, .1, 3), P("LineWidth", .009, .001, .08, .001), P("Graticule", .58), P("Persistence", .78)), true),
        new("oscilloscope-ribbon", "Oscilloscope Ribbon", "Ribbon", "Stereo waveforms weave a translucent ribbon with luminous stitched edges.", 0x9C53FF, 0x21E5FF, 23,
            G("Ribbon", "Ribbon weave", P("Spread", .24, 0, 1), P("Threads", 13, 2, 48, 1), P("TraceWidth", .012, .001, .08, .001), P("Fill", .42)), true),
        new("spectral-waterfall", "Spectral Waterfall", "Waterfall", "A perspective stack of frequency scans with occluding peaks and a warm high-energy crest.", 0x1D6FCB, 0xFF6942, 9,
            G("Fall", "Perspective", P("Perspective", .38, 0, .75), P("Slope", .08, -.4, .4), P("RidgeWidth", .007, .001, .04, .001), P("DepthFade", .58)), true),
        new("polar-equalizer", "Polar Equalizer", "Polar", "Mirrored spectral petals grow around a floating central aperture.", 0xFF3477, 0xFFDA64, 19,
            G("Polar", "Rosette", P("Radius", .36, .05, .85), P("Bands", 80, 12, 192, 1), P("Gap", .13, 0, .85), P("Spin", .1, -2, 2)), true),
        new("laser-harp", "Laser Harp", "Harp", "Bands of audio pluck vibrating laser strings between slanted brass rails.", 0x14BDC9, 0xC5FF39, 47,
            G("Strings", "Strings", P("Strings", 28, 5, 64, 1), P("Fan", .48, 0, .8), P("StringWidth", .024, .003, .16, .001), P("Harmonic", 3, 1, 8, 1)), true),
        new("ferrofluid-crown", "Ferrofluid Crown", "Crown", "Mirror-metal spines rise from a dark liquid pool under a shifting magnetic field.", 0x254D8E, 0xFFC674, 81,
            G("Ferro", "Ferrofluid", P("Spikes", 17, 5, 48, 1), P("Sharpness", 4, 1, 12), P("Gloss", .79), P("Pool", .7))),
        new("chladni-sand", "Chladni Sand", "Sand", "Fine grains gather along the nodal curves of a resonating, brushed metal plate.", 0x336475, 0xFFCD74, 13,
            G("Plate", "Resonance", P("ModeX", 5, 1, 16, 1), P("ModeY", 3, 1, 16, 1), P("BandWidth", .18, .02, .7), P("GrainSize", 1, .3, 3))),
        new("magnetic-fields", "Magnetic Fields", "Magnetic", "Iron filings and travelling lines reveal a wandering pair of opposite magnetic poles.", 0x348AFF, 0xFF5940, 87,
            G("Poles", "Magnetism", P("Separation", .61, .1, 1.5), P("Lines", 24, 4, 80, 1), P("Filings", .68), P("Attraction", .6, .1, 2))),
        new("radio-wave-emitter", "Radio Wave Emitter", "Radio", "Offset beacons send pulsing, intersecting wavefronts across a broadcast chart.", 0x17C2A6, 0xFFF89F, 4,
            G("Radio", "Transmission", P("Beacons", 3, 1, 6, 1), P("Spacing", .28, .08, .8), P("PulseWidth", .06, .01, .48), P("Falloff", 1.42, .1, 4))),
        new("electric-branches", "Electric Branches", "Branches", "An evolving electrical arc splits into finer forks between two charged electrodes.", 0x515AFF, 0xFF99ED, 59,
            G("Arc", "Discharge", P("Forks", 9, 1, 18, 1), P("Jaggedness", .55, 0, 2), P("ArcWidth", .008, .001, .05, .001), P("Flicker", 7, 1, 25))),
        new("diffraction-fan", "Diffraction Fan", "Diffraction", "A fluted fan of interference fringes spreads a beam into spectral orders.", 0x00D5FF, 0xFF5A86, 14,
            G("Grating", "Diffraction", P("Slits", 5, 2, 16, 1), P("Frequency", 6, 1, 18), P("Dispersion", .38), P("Aperture", .73, .1, 1))),
        new("prism-kaleidoscope", "Prism Kaleidoscope", "Prism", "Mirrored shards refract a rotating mosaic of cut glass and scattered caustics.", 0x00EBC3, 0xF73880, 57,
            G("Facets", "Cut glass", P("Sides", 7, 3, 18, 1), P("Bevel", .074, .01, .4), P("Refraction", .43), P("Turn", .17, -1, 1))),
        new("ink-plumes", "Ink Plumes", "Ink", "Two streams of pigment blossom into fine eddies on lightly textured paper.", 0x08276E, 0xD42B53, 27,
            G("Pigment", "Pigment", P("Spread", .55, .1, 2), P("Curl", .59, 0, 2), P("Paper", .89), P("Stain", 1.4, .2, 3))),
        new("kinetic-orrery", "Kinetic Orrery", "Orrery", "An intricate model of nested orbital paths, eclipses, planets and moons.", 0x35D7DA, 0xFFAB44, 32,
            G("Orbitals", "Orbital system", P("Planets", 7, 2, 12, 1), P("Tilt", .52, .15, 1), P("Eccentricity", .19, 0, .65), P("MoonSize", 1, 0, 3))),
        new("origami-bloom", "Origami Bloom", "Origami", "Layered paper petals hinge open, revealing alternating creases and folded shadows.", 0xCB2451, 0xFFCE84, 60,
            G("Petals", "Paper folds", P("Petals", 9, 3, 16, 1), P("Layers", 5, 1, 8, 1), P("Fold", .69), P("Open", .74))),
        new("pulse-membrane", "Pulse Membrane", "Membrane", "A vibrating elastic grid bulges into a reflective, drum-like surface.", 0x0AA5D8, 0xFF51A0, 39,
            G("Lattice", "Membrane", P("Resolution", 24, 8, 54, 1), P("Tension", .67, .1, 2), P("Tilt", .64, .25, 1), P("WireWidth", .05, .01, .25))),
        new("onset-fireworks", "Onset Fireworks", "Fireworks", "Bursts of incandescent comets split into sparkling ballistic trails on musical accents.", 0xEF3888, 0xFFCF57, 77,
            G("Shell", "Firework shells", P("Bursts", 5, 1, 9, 1), P("Rays", 27, 8, 68, 1), P("Gravity", .64, 0, 2), P("TrailLength", .24, .01, .65)))
    ];

    public static bool UsesAudio(string kind) => kind.StartsWith("PzGenerator", StringComparison.Ordinal) ||
        kind.StartsWith("PzAudio", StringComparison.Ordinal);

    public static IEnumerable<ShaderPreset> Presets() => Recipes.Select(r => new ShaderPreset(r.Id, r.Title,
        r.Visualizer ? "Audio visualizers" : "Generators", r.Description, () => Create(r)));

    private static ShaderDocument Create(Recipe recipe)
    {
        var graph = new ShaderDocument { Name = recipe.Title, Mode = ShaderMode.Advanced };
        var kernel = ShaderNodes.Create(recipe.Kind, 545, 95);
        var output = ShaderNodes.Create("Output", 796, 95);
        var positions = new[] { 0, 0 };
        void Input(ShaderNode node, string port, int col, params string[] names)
        {
            node.X = 20 + col * 246;
            node.Y = 25 + 110 * positions[col]++;
            node.AutomationNames = names;
            graph.Nodes.Add(node);
            graph.Connections.Add(new ShaderConnection { Source = node.Id, Target = kernel.Id, Input = port });
        }
        void Color(string channel, int rgb)
        {
            var node = ShaderNodes.Create("Color", 0, 0);
            node.Name = channel;
            node.Values = [(rgb >> 16) / 255d, ((rgb >> 8) & 255) / 255d, (rgb & 255) / 255d, 1];
            Input(node, channel, 0, channel + "R", channel + "G", channel + "B", channel + "A");
        }
        Color("Shadow", recipe.Cool);
        Color("Highlight", recipe.Warm);
        foreach (var group in recipe.Controls)
        {
            var node = ShaderNodes.Create(group.Kind, 0, 0);
            node.Name = group.Label;
            if (group.Kind == "PzFinish") node.Values[2] = recipe.Seed;
            Input(node, group.Label, Shared.Contains(group) ? 0 : 1, group.Fields.Select(f => f.Name).ToArray());
        }
        graph.Nodes.AddRange([kernel, output]);
        graph.Connections.Add(new ShaderConnection { Source = kernel.Id, Target = output.Id, Input = "Color" });
        return graph;
    }

    public static void AddNodes(List<ShaderNodeDefinition> nodes)
    {
        static ShaderPort Port(string name, ShaderValueType type, string expr) => new(name, type) { DefaultExpression = expr };
        static string Color(int rgb) => FormattableString.Invariant($"float4({rgb >> 16}.0, {(rgb >> 8) & 255}.0, {rgb & 255}.0, 255.0) / 255.0");

        nodes.Add(new("PzAudioLevels", "Bass, mid, high, onset", "Audio", Float4, [], [], (_, _) => "ProjectZAudio[0]"));
        nodes.Add(new("PzAudioSpectrum", "Spectrum", "Audio", Float, [Port("Frequency", Float, "uv.x")], [],
            (i, _) => $"PzSpectrum({i[0]})"));
        nodes.Add(new("PzAudioWaveform", "Stereo waveform", "Audio", Float2, [Port("Position", Float, "uv.x")], [],
            (i, _) => $"PzWave({i[0]})"));
        nodes.Add(new("PzAudioHistory", "Spectrum history", "Audio", Float,
            [Port("Frequency", Float, "uv.x"), Port("Age", Float, "uv.y")], [],
            (i, _) => $"PzHistory({i[0]}, {i[1]})"));
        foreach (var group in Recipes.SelectMany(recipe => recipe.Controls).DistinctBy(group => group.Kind))
            nodes.Add(new(group.Kind, group.Label, "Generator controls", group.Fields.Length == 1 ? Float : Float4, [], group.Fields,
                (_, values) => values.Length == 1 ? values[0] : $"float4({string.Join(", ", values)})"));
        foreach (var recipe in Recipes)
        {
            var inputs = new List<ShaderPort>
            {
                Port("UV", Float2, "uv"), Port("Shadow", Float4, Color(recipe.Cool)), Port("Highlight", Float4, Color(recipe.Warm))
            };
            foreach (var group in recipe.Controls)
                inputs.Add(group.Fields.Length == 1 ? Port(group.Label, Float, "0.0") : Port(group.Label, Float4, "float4(" + string.Join(", ", group.Fields.Select(p => ShaderGenerator.FormatNumber(p.DefaultValue))) + ")"));
            nodes.Add(new(recipe.Kind, recipe.Title, recipe.Visualizer ? "Audio visualizers" : "Generators", Float4, inputs.ToArray(), [],
                (i, _) => $"PzLoop{recipe.Kernel}({string.Join(", ", i)})"));
        }
    }

    // Each generator gets an independently keyable phase input. Audio contributes
    // integrated travel, so a transient advances the motion instead of undoing it
    // when its envelope decays. Values are offsets from the authored design.
    private static (string Name, string Component, double Range) Accent(string kernel) => kernel switch
    {
        "Nebula" => ("SwirlPhase", "d0.z", .54),
        "Tunnel" => ("TwistPhase", "d0.y", .85),
        "Skyline" => ("RiverPhase", "d0.z", .096),
        "Scope" => ("PersistencePhase", "d0.w", .21),
        "Ribbon" => ("SpreadPhase", "d0.x", .20),
        "Waterfall" => ("SlopePhase", "d0.y", .24),
        "Polar" => ("PetalPhase", "d0.x", .19),
        "Harp" => ("FanPhase", "d0.y", .31),
        "Crown" => ("SpinePhase", "d0.y", 2.8),
        "Sand" => ("ResonancePhase", "d0.z", .13),
        "Magnetic" => ("PolePhase", "d0.x", .38),
        "Radio" => ("SpacingPhase", "d0.y", .14),
        "Branches" => ("ArcPhase", "d0.y", .41),
        "Diffraction" => ("DispersionPhase", "d0.z", .37),
        "Prism" => ("RefractionPhase", "d0.z", .39),
        "Ink" => ("CurlPhase", "d0.y", .54),
        "Orrery" => ("OrbitPhase", "d0.y", .31),
        "Origami" => ("BloomPhase", "d0.w", .36),
        "Membrane" => ("TensionPhase", "d0.y", .51),
        "Fireworks" => ("TrailPhase", "d0.w", .19),
        _ => throw new InvalidOperationException("Missing generator motion channel.")
    };

    private static void EmitCycle(StringBuilder source, Recipe r)
    {
        var accent = Accent(r.Kernel);
        int count = r.Design is null ? Nebula.Length : 1;
        string fields = string.Join(", ", Enumerable.Range(0, count).Select(i => $"float4 d{i}"));
        string design = string.Join(", ", Enumerable.Range(0, count).Select(i => $"d{i}"));
        string args = "uv, low, high, framing, lighting, motion, response, finish, cycle";
        // Overlap the last eighth with the lead-in. No reversal, pause or reset of
        // a nonperiodic noise field. Both samples share the same music and gas.
        source.AppendLine($$"""
            float4 PzLoop{{r.Kernel}}(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
                float4 motion, float4 response, float4 finish, float4 cycle, {{fields}}, float accent)
            {
                float duration = clamp(cycle.x, 1.0, 120.0);
                float elapsed = Time * clamp(motion.x, 0.0, 4.0);
                float u = frac(elapsed / duration);
                float offset = min(1.6, duration * .125);
                float head = u * duration + offset;
                float4 energy = ProjectZAudio[473];
                float travel = clamp(cycle.w, 0, 2) * (energy.x * clamp(response.x, 0, 3) + energy.z * clamp(response.y, 0, 3));
                float phase = u * PzTau + accent + travel + finish.z * .17;
                float shape = .68 * sin(phase * 2) + .32 * sin(phase * 3 + .9);
                {{accent.Component}} += {{ShaderGenerator.FormatNumber(accent.Range)}} * clamp(cycle.y, 0, 2) * shape;
                float4 front = Pz{{r.Kernel}}({{args}}, head, {{design}});
                [branch] if (head > duration)
                {
                    float4 back = Pz{{r.Kernel}}({{args}}, head - duration, {{design}});
                    front = lerp(front, back, smoothstep(0, offset, head - duration));
                }
                return front;
            }
            """);
    }

    private static string Resource(string name)
    {
        using var stream = typeof(GeneratorLibrary).Assembly.GetManifestResourceStream($"Generator.{name}.hlsl")
            ?? throw new InvalidOperationException($"Missing generator kernel {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static void EmitFunctions(StringBuilder source, IEnumerable<ShaderNode> nodes, bool video)
    {
        var kinds = nodes.Select(n => n.Kind).ToHashSet(StringComparer.Ordinal);
        if (!kinds.Any(UsesAudio)) return;
        source.AppendLine(video ? $"cbuffer ProjectZVideoAudio : register(b2) {{ float4 ProjectZAudio[{ShaderAudioFrame.FloatCount / 4}]; }};"
            : $"float4 ProjectZAudio[{ShaderAudioFrame.FloatCount / 4}];");
        source.AppendLine(Resource("Audio"));
        if (!kinds.Any(k => k.StartsWith("PzGenerator", StringComparison.Ordinal))) return;
        source.AppendLine(Resource("Common"));
        foreach (var r in Recipes.Where(r => kinds.Contains(r.Kind)))
        {
            if (r.Kernel == "Nebula" && video) source.AppendLine("#define PZ_VIDEO_NEBULA 1");
            source.AppendLine(Resource(r.Kernel));
            EmitCycle(source, r);
        }
    }
}

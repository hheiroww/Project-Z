namespace ProjectZ.StudioScenes;

public sealed partial class StudioSceneDialog
{
    private static readonly string[] PageNames = ["Scene", "Terrain", "Materials", "Model", "Rig", "Lighting", "Path"];
    private readonly int[] _scrollRows = new int[PageNames.Length];
    private EditorRow[][] _rows = [];
    private int _page;
    private int _terrainPreset;
    private int _materialPreset;
    private StudioTerrainTextureLayer _textureLayer;
    private StudioTerrainTextureChannel _textureChannel;
    private StudioIk? _draftChain;

    private abstract record EditorRow(string Label);

    private sealed record NumberRow(string Label, Func<float> Value, Action<float> Set,
        float Minimum, float Maximum, float Step) : EditorRow(Label);

    private sealed record ChoiceRow(string Label, string[] Options, Func<int> Selected, Action<int> Select) : EditorRow(Label);

    private sealed record ToggleRow(string Label, Func<bool> Value, Action<bool> Set) : EditorRow(Label);

    private sealed record SwatchRow(string Label, Func<int> Value, Action<int> Set) : EditorRow(Label);

    private sealed record TextRow(string Label, Func<string> Value) : EditorRow(Label);

    private sealed record ActionRow(string Label, Func<string> Caption, Action Invoke, Func<bool>? Enabled = null) : EditorRow(Label);

    private void BuildSettings()
    {
        var scene = Scene;
        var terrain = scene.Terrain;
        var material = terrain.Material;
        var model = scene.Model;
        var animations = _renderer?.Animations ?? Array.Empty<string>();

        _rows =
        [
            [
                new ChoiceRow("Contents", ["Terrain", "3D model", "Terrain and model", "Open ocean"], () => (int)scene.Kind, SetSceneKind),
                new ToggleRow("Free camera", () => scene.Camera.FreeMovement, EnableFreeCamera),
                ..(scene.Camera.FreeMovement ? new EditorRow[]
                {
                    new NumberRow("Camera X", () => CameraX, value => CameraX = value, -1_000_000, 1_000_000, .1f),
                    new NumberRow("Camera Y", () => CameraY, value => CameraY = value, scene.HasOcean ? .35f : -1_000_000, 1_000_000, .1f),
                    new NumberRow("Camera Z", () => CameraZ, value => CameraZ = value, -1_000_000, 1_000_000, .1f),
                    new TextRow("Preview movement", () => "Click preview, then WASD and Q/E")
                } : []),
                new NumberRow("Camera yaw", () => InputCamera.Yaw, value => InputCamera.Yaw = value, -3600, 3600, 1),
                new NumberRow("Camera pitch", () => InputCamera.Pitch, value => InputCamera.Pitch = value, -89, 89, 1),
                new NumberRow("Camera roll", () => InputCamera.Roll, value => InputCamera.Roll = value, -3600, 3600, 1),
                new NumberRow("Camera zoom", () => InputCamera.Zoom, value => InputCamera.Zoom = value, .2f, 3, .05f),
                new NumberRow("Field of view", () => InputCamera.FieldOfView, value => InputCamera.FieldOfView = value, 18, 90, 1),
                new ToggleRow("Show sky", () => scene.Sky.Enabled, enabled => scene.Sky.Enabled = enabled),
                new SwatchRow("Sky color", () => scene.Sky.TopColor, color => scene.Sky.TopColor = color),
                new SwatchRow("Horizon color", () => scene.Sky.HorizonColor, color => scene.Sky.HorizonColor = color)
            ],
            [
                new ChoiceRow("Terrain preset", ["Custom", "Alpine", "Desert", "Island", "Temperate forest"], () => _terrainPreset, SetTerrainPreset),
                new ChoiceRow("Quality", ["Custom", "Draft", "Balanced", "High", "Ultra"],
                    () => TerrainQuality(terrain), value => SetTerrainQuality(terrain, value)),
                new NumberRow("Seed", () => terrain.Seed, value => terrain.Seed = (int)value, -1000000, 1000000, 1),
                new NumberRow("Mesh resolution", () => terrain.Grid, value => terrain.Grid = (int)value, 9, 257, 8),
                new NumberRow("Frequency", () => terrain.Frequency, value => terrain.Frequency = value, .25f, 12, .05f),
                new NumberRow("Relief", () => terrain.Relief, value => terrain.Relief = value, 0, 2, .05f),
                new NumberRow("Roughness", () => terrain.Roughness, value => terrain.Roughness = value, 0, 1, .05f),
                new NumberRow("Ridges", () => terrain.Ridge, value => terrain.Ridge = value, 0, 1, .05f),
                new ToggleRow("Endless terrain", () => terrain.Endless, value => terrain.Endless = value),
                new ToggleRow("Show water", () => terrain.ShowWater, value => terrain.ShowWater = value),
                new NumberRow("Water level", () => terrain.WaterLevel, value => terrain.WaterLevel = value, 0, 1, .02f),
                new SwatchRow("Low elevation", () => terrain.LowColor, value => terrain.LowColor = value),
                new SwatchRow("High elevation", () => terrain.HighColor, value => terrain.HighColor = value),
                new SwatchRow("Water color", () => terrain.WaterColor, value => terrain.WaterColor = value),
                new ActionRow("Paint terrain elevation", () => "Open painter", () => PaintTerrainRelief(terrain)),
                new ActionRow("Painted relief image", () => terrain.ReliefMap is { } relief ? Path.GetFileName(relief.Image) : "Choose image",
                    () => ChooseTerrainMap("Choose a height image with alpha", relative => terrain.ReliefMap =
                        (terrain.ReliefMap ?? new StudioTerrainReliefMap()) with { Image = relative })),
                new ActionRow("Clear relief image", () => "Clear", () => terrain.ReliefMap = null, () => terrain.ReliefMap is not null),
                new NumberRow("Painted relief strength", () => terrain.ReliefMap?.Strength ?? 0, value =>
                {
                    if (terrain.ReliefMap is { } relief) terrain.ReliefMap = relief with { Strength = value };
                }, 0, 2, .025f),
                new NumberRow("Relief map width", () => terrain.ReliefMap?.Width ?? 3.2f, value =>
                {
                    if (terrain.ReliefMap is { } relief) terrain.ReliefMap = relief with { Width = value };
                }, .05f, 100, .05f),
                new NumberRow("Relief map length", () => terrain.ReliefMap?.Depth ?? 3.2f, value =>
                {
                    if (terrain.ReliefMap is { } relief) terrain.ReliefMap = relief with { Depth = value };
                }, .05f, 100, .05f),
                new NumberRow("Relief center X", () => terrain.ReliefMap?.CenterX ?? 0, value =>
                {
                    if (terrain.ReliefMap is { } relief) terrain.ReliefMap = relief with { CenterX = value };
                }, -1000, 1000, .1f),
                new NumberRow("Relief center Z", () => terrain.ReliefMap?.CenterZ ?? 0, value =>
                {
                    if (terrain.ReliefMap is { } relief) terrain.ReliefMap = relief with { CenterZ = value };
                }, -1000, 1000, .1f),
                new ToggleRow("Vegetation and rocks", () => terrain.Foliage?.Enabled == true, value => EditFoliage(terrain, old => old with { Enabled = value })),
                new ChoiceRow("Tree species", Enum.GetNames<StudioTerrainTreeSpecies>(), () => (int)(terrain.Foliage?.TreeSpecies ?? StudioTerrainTreeSpecies.Mixed),
                    value => EditFoliage(terrain, old => old with { TreeSpecies = (StudioTerrainTreeSpecies)value })),
                new NumberRow("Tree density", () => terrain.Foliage?.TreeDensity ?? .38f, value => EditFoliage(terrain, old => old with { TreeDensity = value }), 0, 1, .05f),
                new NumberRow("Tree size", () => terrain.Foliage?.TreeSize ?? 1, value => EditFoliage(terrain, old => old with { TreeSize = value }), .25f, 3, .05f),
                new NumberRow("Grass coverage", () => terrain.Foliage?.GrassCoverage ?? .28f, value => EditFoliage(terrain, old => old with { GrassCoverage = value }), 0, 1, .05f),
                new NumberRow("Grass height", () => terrain.Foliage?.GrassHeight ?? 1, value => EditFoliage(terrain, old => old with { GrassHeight = value }), .25f, 3, .05f),
                new NumberRow("Rock density", () => terrain.Foliage?.RockDensity ?? .24f, value => EditFoliage(terrain, old => old with { RockDensity = value }), 0, 1, .05f),
                new NumberRow("Rock size", () => terrain.Foliage?.RockSize ?? 1, value => EditFoliage(terrain, old => old with { RockSize = value }), .25f, 3, .05f)
            ],
            [
                new ToggleRow("Terrain materials", () => material.Enabled, value => material.Enabled = value),
                new ChoiceRow("Texture preset", Enum.GetNames<StudioTerrainTexturePreset>(), () => (int)material.TexturePreset,
                    value => material.TexturePreset = (StudioTerrainTexturePreset)value),
                new ChoiceRow("Material layer", Enum.GetNames<StudioTerrainTextureLayer>(), () => (int)_textureLayer,
                    value => _textureLayer = (StudioTerrainTextureLayer)value),
                new ChoiceRow("Map channel", ["Base color", "Normal", "Roughness", "Metallic", "Ambient occlusion", "Height"], () => (int)_textureChannel,
                    value => _textureChannel = (StudioTerrainTextureChannel)value),
                new ActionRow("Custom map", () => SelectedTexture(material) is { } input ? Path.GetFileName(input) : "Choose image",
                    () => ChooseTerrainMap("Choose terrain material map", relative => SetTexture(material, relative))),
                new ActionRow("Use preset map", () => "Clear override", () => SetTexture(material, null), () => SelectedTexture(material) is not null),
                new NumberRow("World tile size", () => material.GetTextures(_textureLayer)?.TileSize ?? 1, value =>
                    EditTextures(material, old => old with { TileSize = value }), .1f, 16, .05f),
                new ToggleRow("Invert normal green", () => material.GetTextures(_textureLayer)?.InvertNormalGreen == true, value =>
                    EditTextures(material, old => old with { InvertNormalGreen = value })),
                new ChoiceRow("Altitude preset", ["Custom", .. Enum.GetNames<StudioTerrainAltitudePreset>()],
                    () => _materialPreset, value => SetAltitudePreset(material, value)),
                new NumberRow("Texture resolution", () => material.TextureResolution, value => material.TextureResolution = (int)value,
                    StudioTerrainMaterial.MinimumTextureResolution, StudioTerrainMaterial.MaximumTextureResolution, 64),
                new NumberRow("Texture scale", () => material.TextureScale, value => material.TextureScale = value, .25f, 8, .05f),
                new NumberRow("Texture strength", () => material.TextureStrength, value => material.TextureStrength = value, 0, 1, .05f),
                new ToggleRow("Surface lighting detail", () => material.Detail is not null, value => material.Detail = value ? new() : null),
                new NumberRow("Normal strength", () => material.Detail?.NormalStrength ?? .7f, value => EditSurface(material, old => old with { NormalStrength = value }), 0, 2, .05f),
                new NumberRow("Surface roughness", () => material.Detail?.Roughness ?? .7f, value => EditSurface(material, old => old with { Roughness = value }), .045f, 1, .025f),
                new NumberRow("Metallic", () => material.Detail?.Metallic ?? 0, value => EditSurface(material, old => old with { Metallic = value }), 0, 1, .05f),
                new NumberRow("Ambient occlusion", () => material.Detail?.AmbientOcclusion ?? .65f, value => EditSurface(material, old => old with { AmbientOcclusion = value }), 0, 1, .05f),
                new NumberRow("Material height", () => material.Detail?.HeightStrength ?? .45f, value => EditSurface(material, old => old with { HeightStrength = value }), 0, 1, .05f),
                new NumberRow("Anti-tiling", () => material.Detail?.AntiTiling ?? .85f, value => EditSurface(material, old => old with { AntiTiling = value }), 0, 1, .05f),
                new SwatchRow("Sand color", () => material.SandColor, value => material.SandColor = value),
                new SwatchRow("Soil color", () => material.SoilColor, value => material.SoilColor = value),
                new SwatchRow("Grass color", () => material.GrassColor, value => material.GrassColor = value),
                new SwatchRow("Rock color", () => material.RockColor, value => material.RockColor = value),
                new NumberRow("Sand altitude", () => material.SandAltitude, value => material.SandAltitude = value, 0, 1, .025f),
                new NumberRow("Grass altitude", () => material.GrassAltitude, value => material.GrassAltitude = value, 0, 1, .025f),
                new NumberRow("Rock slope", () => material.RockSlope, value => material.RockSlope = value, 0, 1, .025f),
                new NumberRow("Altitude blend", () => material.AltitudeBlend, value => material.AltitudeBlend = value, .005f, .4f, .01f),
                new ToggleRow("Show snow", () => material.SnowEnabled, value => material.SnowEnabled = value),
                new SwatchRow("Snow color", () => terrain.SnowColor, value => terrain.SnowColor = value),
                new NumberRow("Snow altitude", () => material.SnowAltitude, value => material.SnowAltitude = value, 0, 1, .025f),
                new NumberRow("Snow slope", () => material.SnowSlope, value => material.SnowSlope = value, 0, 1, .025f),
                new NumberRow("Snow blend", () => material.SnowBlend, value => material.SnowBlend = value, .005f, .4f, .01f)
            ],
            [
                new TextRow("Asset", () => ModelPath is null ? "Choose a model" : Path.GetFileName(ModelPath)),
                new ChoiceRow("Animation", ["Rest pose", .. animations], () => model.Animation + 1, value => model.Animation = value - 1),
                new NumberRow("Playback speed", () => model.Speed, value => model.Speed = value, .05f, 10, .05f),
                new ToggleRow("Loop animation", () => model.Loop, value => model.Loop = value),
                new NumberRow("Rotate X", () => model.RotationX, value => model.RotationX = value, -3600, 3600, 1),
                new NumberRow("Rotate Y", () => model.RotationY, value => model.RotationY = value, -3600, 3600, 1),
                new NumberRow("Rotate Z", () => model.RotationZ, value => model.RotationZ = value, -3600, 3600, 1),
                new NumberRow("Scale", () => model.Scale, value => model.Scale = value, .025f, 8, .05f),
                new NumberRow("Offset X", () => model.OffsetX, value => model.OffsetX = value, -10, 10, .05f),
                new NumberRow("Offset Y", () => model.OffsetY, value => model.OffsetY = value, -10, 10, .05f),
                new NumberRow("Offset Z", () => model.OffsetZ, value => model.OffsetZ = value, -10, 10, .05f)
            ],
            BuildRig(model),
            BuildLighting(),
            BuildPath()
        ];
        if (scene.HasOcean)
            _rows[1] = BuildOcean(scene.Ocean);
        _popup = null;
        _numberEdit = null;
    }

    private static void EditFoliage(StudioTerrain terrain, Func<StudioTerrainFoliage, StudioTerrainFoliage> edit) =>
        terrain.Foliage = edit(terrain.Foliage ?? new StudioTerrainFoliage { Enabled = false });

    private static void EditSurface(StudioTerrainMaterial material, Func<StudioTerrainSurfaceDetail, StudioTerrainSurfaceDetail> edit) =>
        material.Detail = edit(material.Detail ?? new StudioTerrainSurfaceDetail());

    private string? SelectedTexture(StudioTerrainMaterial material) => material.GetTextures(_textureLayer)?.Get(_textureChannel);

    private void SetTexture(StudioTerrainMaterial material, string? path) => EditTextures(material, old => old.With(_textureChannel, path));

    private void EditTextures(StudioTerrainMaterial material, Func<StudioTerrainTextureSet, StudioTerrainTextureSet> edit) =>
        material.SetTextures(_textureLayer, edit(material.GetTextures(_textureLayer) ?? new StudioTerrainTextureSet()));

    private EditorRow[] BuildOcean(StudioOcean ocean) =>
    [
        new ChoiceRow("Optics preset", ["Custom", "Clear coast", "Deep ocean"], () =>
            (ocean.Depth, ocean.WaterClarity, ocean.SubsurfaceScattering, ocean.SeabedRelief, ocean.RefractionIndex) switch
            {
                (3.8f, .96f, 1f, .85f, 1.333f) => 1,
                (70f, .72f, 1f, 0f, 1.333f) => 2,
                _ => 0
            }, index =>
            {
                if (index > 0) ocean.ApplyOpticsPreset(index == 1 ? StudioOceanOpticsPreset.ClearCoast : StudioOceanOpticsPreset.DeepOcean);
            }),
        new NumberRow("Depth (m)", () => ocean.Depth, value => ocean.Depth = value, 1, 1000, .25f),
        new NumberRow("Water clarity", () => ocean.WaterClarity, value => ocean.WaterClarity = value, 0, 1, .025f),
        new NumberRow("Subsurface scattering", () => ocean.SubsurfaceScattering, value => ocean.SubsurfaceScattering = value, 0, 2, .05f),
        new NumberRow("Seabed relief", () => ocean.SeabedRelief, value => ocean.SeabedRelief = value, 0, 1, .05f),
        new NumberRow("Refraction index", () => ocean.RefractionIndex, value => ocean.RefractionIndex = value, 1.30f, 1.40f, .005f),
        new NumberRow("Seed", () => ocean.Seed, value => ocean.Seed = (int)value, -1000000, 1000000, 1),
        new ChoiceRow("Wave resolution", ["64", "128", "256"], () => ocean.FftResolution switch { 64 => 0, 256 => 2, _ => 1 },
            index => ocean.FftResolution = 64 << index),
        new NumberRow("Wind speed (m/s)", () => ocean.WindSpeed, value => ocean.WindSpeed = value, 1, 35, .5f),
        new NumberRow("Wind direction", () => ocean.WindDirection, value => ocean.WindDirection = value, -3600, 3600, 2),
        new NumberRow("Wind fetch (m)", () => ocean.Fetch, value => ocean.Fetch = value, 100, 1000000, 500),
        new NumberRow("Swell", () => ocean.Swell, value => ocean.Swell = value, 0, 1, .025f),
        new NumberRow("Wave scale", () => ocean.WaveScale, value => ocean.WaveScale = value, 0, 3, .05f),
        new NumberRow("Choppiness", () => ocean.Choppiness, value => ocean.Choppiness = value, 0, 3, .05f),
        new NumberRow("Foam", () => ocean.Foam, value => ocean.Foam = value, 0, 2, .05f),
        new NumberRow("Crest spray", () => ocean.Spray, value => ocean.Spray = value, 0, 2, .05f),
        new NumberRow("Roughness", () => ocean.Roughness, value => ocean.Roughness = value, .025f, .75f, .02f),
        new NumberRow("Audio response", () => ocean.AudioResponse, value => ocean.AudioResponse = value, 0, 2, .05f),
        Scene.Camera.FreeMovement
            ? new NumberRow("Camera Y (m)", () => CameraY, value => CameraY = value, .35f, 1_000_000, .2f)
            : new NumberRow("Eye height (m)", () => ocean.EyeHeight, value => ocean.EyeHeight = value, .5f, 150, .2f),
        new NumberRow("Sun elevation", () => ocean.SunElevation, value => ocean.SunElevation = value, -10, 90, 1),
        new NumberRow("Sun azimuth", () => ocean.SunAzimuth, value => ocean.SunAzimuth = value, -3600, 3600, 1),
        new NumberRow("Sun intensity", () => ocean.SunIntensity, value => ocean.SunIntensity = value, 0, 3, .05f),
        new NumberRow("Cloud coverage", () => ocean.CloudCoverage, value => ocean.CloudCoverage = value, 0, 1, .025f),
        new NumberRow("Haze", () => ocean.Haze, value => ocean.Haze = value, 0, 2, .05f),
        new SwatchRow("Water tint", () => ocean.WaterColor, value => ocean.WaterColor = value),
        new SwatchRow("Whitecap color", () => ocean.FoamColor, value => ocean.FoamColor = value),
        new SwatchRow("Seabed color", () => ocean.SandColor, value => ocean.SandColor = value),
        new SwatchRow("Sun color", () => ocean.SunColor, value => ocean.SunColor = value)
    ];

    private EditorRow[] BuildRig(StudioModel model)
    {
        var joints = _renderer?.Joints;
        if (joints is null || joints.Count < 3)
            return [new TextRow("Inverse kinematics", () => "Choose a skinned model")];

        var jointNames = joints.Select((joint, index) => $"[{index}] {joint.Name}").ToArray();
        var chain = model.Ik ?? (_draftChain ??= InitialChain(joints));
        return
        [
            new ToggleRow("Two-bone IK", () => model.Ik is not null, value => model.Ik = value ? chain : null),
            new ChoiceRow("Root joint", jointNames, () => chain.Root, value => chain.Root = value),
            new ChoiceRow("Bend joint", jointNames, () => chain.Bend, value => chain.Bend = value),
            new ChoiceRow("Tip joint", jointNames, () => chain.Tip, value => chain.Tip = value),
            new NumberRow("Target X", () => chain.TargetX, value => chain.TargetX = value, -100, 100, .05f),
            new NumberRow("Target Y", () => chain.TargetY, value => chain.TargetY = value, -100, 100, .05f),
            new NumberRow("Target Z", () => chain.TargetZ, value => chain.TargetZ = value, -100, 100, .05f),
            new NumberRow("Pole X", () => chain.PoleX, value => chain.PoleX = value, -100, 100, .05f),
            new NumberRow("Pole Y", () => chain.PoleY, value => chain.PoleY = value, -100, 100, .05f),
            new NumberRow("Pole Z", () => chain.PoleZ, value => chain.PoleZ = value, -100, 100, .05f),
            new NumberRow("IK weight", () => chain.Weight, value => chain.Weight = value, 0, 1, .05f)
        ];
    }

    private static StudioIk InitialChain(IReadOnlyList<StudioJoint> joints)
    {
        for (var tip = 0; tip < joints.Count; tip++)
        {
            var bend = joints[tip].Parent;
            if ((uint)bend < joints.Count && (uint)joints[bend].Parent < joints.Count)
                return new StudioIk { Root = joints[bend].Parent, Bend = bend, Tip = tip };
        }
        return new StudioIk();
    }

    private void SetSceneKind(int index)
    {
        var wanted = (StudioSceneKind)index;
        if (Scene.Kind == wanted) return;
        if (wanted == StudioSceneKind.Ocean && Scene.Camera == new StudioCamera() && Scene.Sky == new StudioSky())
        {
            var defaults = StudioScene.CreateOcean();
            Scene.Camera = defaults.Camera;
            Scene.Sky = defaults.Sky;
        }
        Scene.Kind = wanted;
        LoadRenderer();
    }

    private void SetTerrainPreset(int index)
    {
        _terrainPreset = index;
        _materialPreset = 0;
        if (index == 0) return;
        var previous = Scene.Terrain;
        Scene.Terrain = index switch
        {
            1 => new() { Seed = 173, Relief = .82f, Ridge = .67f, WaterLevel = .24f },
            2 => new() { Seed = 824, Relief = .43f, Roughness = .59f, Ridge = .38f, ShowWater = false,
                LowColor = unchecked((int)0xffa85037), HighColor = unchecked((int)0xffd39f64), SnowColor = unchecked((int)0xffffd5a3) },
            3 => new() { Seed = 916, Relief = .56f, Roughness = .35f, Frequency = 1.8f, WaterLevel = .35f,
                LowColor = unchecked((int)0xff489177), HighColor = unchecked((int)0xff728855), WaterColor = unchecked((int)0xc8236482) },
            _ => new() { Seed = 457, Relief = .68f, Roughness = .45f, Ridge = .40f, WaterLevel = .25f }
        };
        var chosen = index switch { 1 => StudioTerrainAltitudePreset.Alpine, 2 => StudioTerrainAltitudePreset.Arid,
            3 => StudioTerrainAltitudePreset.Coastal, _ => StudioTerrainAltitudePreset.Temperate };
        var palette = index switch { 1 => StudioTerrainTexturePreset.Alpine, 2 => StudioTerrainTexturePreset.Desert,
            3 => StudioTerrainTexturePreset.Island, _ => StudioTerrainTexturePreset.Temperate };
        Scene.Terrain.Material = previous.Material with { TexturePreset = palette,
            Detail = previous.Material.Detail ?? new StudioTerrainSurfaceDetail() };
        Scene.Terrain.Material.ApplyAltitudePreset(chosen);
        Scene.Terrain.ReliefMap = previous.ReliefMap;
        Scene.Terrain.Foliage = index switch
        {
            1 => new() { TreeSpecies = StudioTerrainTreeSpecies.Pine, TreeDensity = .33f, GrassCoverage = .16f, RockDensity = .52f },
            2 => new() { TreeDensity = 0, GrassCoverage = .10f, GrassHeight = .55f, RockDensity = .72f },
            3 => new() { TreeSpecies = StudioTerrainTreeSpecies.Broadleaf, TreeDensity = .52f, GrassCoverage = .63f },
            _ => new() { TreeDensity = .71f, GrassCoverage = .42f, RockDensity = .21f }
        };
        _materialPreset = (int)chosen + 1;
        Scene.Sky = index switch
        {
            2 => new() { Enabled = true, TopColor = unchecked((int)0xff493044), HorizonColor = unchecked((int)0xffdf9273) },
            3 => new() { Enabled = true, TopColor = unchecked((int)0xff164c7e), HorizonColor = unchecked((int)0xffa1c6ca) },
            _ => new() { Enabled = true }
        };
        BuildSettings();
    }

    private static int TerrainQuality(StudioTerrain terrain) => (terrain.Grid, terrain.Material.TextureResolution) switch
    {
        (33, 128) => 1, (65, 256) => 2, (129, 512) => 3, (257, 1024) => 4, _ => 0
    };

    private static void SetTerrainQuality(StudioTerrain terrain, int index)
    {
        if (index == 0) return;
        (terrain.Grid, terrain.Material.TextureResolution) = index switch
        {
            1 => (33, 128), 2 => (65, 256), 3 => (129, 512), _ => (257, 1024)
        };
    }

    private void SetAltitudePreset(StudioTerrainMaterial material, int index)
    {
        _materialPreset = index;
        _terrainPreset = 0;
        if (index > 0)
            material.ApplyAltitudePreset((StudioTerrainAltitudePreset)(index - 1));
    }
}

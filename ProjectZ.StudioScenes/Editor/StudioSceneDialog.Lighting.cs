namespace ProjectZ.StudioScenes;

public sealed partial class StudioSceneDialog
{
    private enum LightingPage { Environment, DirectionalLights, Volumetrics }

    private LightingPage _lightingPage;
    private int _selectedDirectionalLight;

    private EditorRow[] BuildLighting() =>
    [
        new ChoiceRow("Controls", ["Environment", "Directional lights", "Clouds and shafts"], () => (int)_lightingPage,
            selected => { _lightingPage = (LightingPage)selected; _scrollRows[_page] = 0; BuildSettings(); }),
        ..(_lightingPage switch
        {
            LightingPage.DirectionalLights => BuildDirectionalLights(),
            LightingPage.Volumetrics => BuildVolumetrics(),
            _ => BuildEnvironmentLighting()
        })
    ];

    private EditorRow[] BuildEnvironmentLighting()
    {
        var lighting = Scene.Lighting;
        return
        [
            SceneLightingToggle(),
            ..(lighting is null ? [] : new EditorRow[]
            {
                new NumberRow("Ambient light", () => lighting.AmbientStrength, value => lighting.AmbientStrength = value, 0, 2, .025f),
                new NumberRow("Exposure (EV)", () => lighting.Exposure, value => lighting.Exposure = value, -5, 5, .1f),
                new ToggleRow("Shadows", () => lighting.Shadows, value => lighting.Shadows = value),
                new ChoiceRow("Ray tracing quality", Enum.GetNames<StudioRayQuality>(), () => (int)lighting.RayQuality,
                    value => lighting.RayQuality = (StudioRayQuality)value),
                new NumberRow("Reflections", () => lighting.Reflections, value => lighting.Reflections = value, 0, 1, .025f),
                new NumberRow("Indirect light", () => lighting.BounceStrength, value => lighting.BounceStrength = value, 0, 1, .025f)
            })
        ];
    }

    private ToggleRow SceneLightingToggle() => new("Scene lighting", () => Scene.Lighting?.Enabled == true, value =>
    {
        (Scene.Lighting ??= new StudioSceneLighting()).Enabled = value;
        BuildSettings();
    });

    private EditorRow[] BuildDirectionalLights()
    {
        var lighting = Scene.Lighting;
        var lights = lighting?.DirectionalLights;
        var count = lights?.Count ?? 0;
        var canAdd = count < StudioSceneLighting.MaximumDirectionalLights;
        var add = new ActionRow("Directional lights", () => canAdd ? "Add light" : "Maximum lights added", AddDirectionalLight, () => canAdd);
        if (lights is null || count == 0)
            return [SceneLightingToggle(), add];

        _selectedDirectionalLight = Math.Clamp(_selectedDirectionalLight, 0, count - 1);
        var light = lights[_selectedDirectionalLight];
        return
        [
            SceneLightingToggle(),
            add,
            new ChoiceRow("Selected light", lights.Select(item => $"{item.Slot} · {item.Name}").ToArray(), () => _selectedDirectionalLight,
                selected => { _selectedDirectionalLight = selected; BuildSettings(); }),
            new ToggleRow("Enabled", () => light.Enabled, value => light.Enabled = value),
            new NumberRow("Heading (°)", () => light.Heading, value => light.Heading = value, -360, 360, 1),
            new NumberRow("Elevation (°)", () => light.Elevation, value => light.Elevation = value, -89, 89, 1),
            new NumberRow("Intensity", () => light.Intensity, value => light.Intensity = value, 0, 8, .05f),
            new SwatchRow("Light color", () => light.Color, value => light.Color = value),
            new ToggleRow("Cast shadows", () => light.CastShadows, value => light.CastShadows = value),
            new ActionRow("Name", () => "Rename light", () => RenameDirectionalLight(light)),
            new ActionRow("Remove light", () => "Remove", () =>
            {
                lights.RemoveAt(_selectedDirectionalLight);
                BuildSettings();
                Edited();
            })
        ];
    }

    private void AddDirectionalLight()
    {
        if (Scene.Lighting is null)
        {
            Scene.Lighting = new StudioSceneLighting();
            _selectedDirectionalLight = 0;
        }
        else
        {
            var lights = Scene.Lighting.DirectionalLights;
            if (lights.Count >= StudioSceneLighting.MaximumDirectionalLights) return;
            var slot = Enumerable.Range(1, StudioSceneLighting.MaximumDirectionalLights)
                .First(candidate => lights.All(light => light.Slot != candidate));
            var index = lights.Count + 1;
            while (lights.Any(light => light.Name.Equals($"Directional light {index}", StringComparison.OrdinalIgnoreCase)))
                index++;
            lights.Add(new StudioDirectionalLight
            {
                Slot = slot,
                Name = $"Directional light {index}",
                Heading = -35 + lights.Count * 90,
                Intensity = lights.Count == 0 ? 1.15f : .55f
            });
            _selectedDirectionalLight = lights.Count - 1;
        }
        BuildSettings();
        Edited();
    }

    private void RenameDirectionalLight(StudioDirectionalLight light) => RunFileAction(() =>
    {
        using var prompt = new Form
        {
            Text = "Rename directional light", ClientSize = new Size(338, 96), FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false
        };
        var text = new TextBox { Text = light.Name, MaxLength = 48, Bounds = new Rectangle(12, 16, 314, 24), AccessibleName = "Light name" };
        var accept = new Button { Text = "Rename", DialogResult = DialogResult.OK, Bounds = new Rectangle(164, 55, 76, 27) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(250, 55, 76, 27) };
        text.TextChanged += (_, _) => accept.Enabled = !string.IsNullOrWhiteSpace(text.Text);
        prompt.AcceptButton = accept;
        prompt.CancelButton = cancel;
        prompt.Controls.AddRange([text, accept, cancel]);
        prompt.ActiveControl = text;
        text.SelectAll();
        if (prompt.ShowDialog(this) != DialogResult.OK) return;
        light.Name = text.Text.Trim();
        BuildSettings();
        Edited();
    });

    private EditorRow[] BuildVolumetrics()
    {
        var sky = Scene.Sky;
        var settings = sky.Volumetrics;
        return
        [
            new ToggleRow("Show sky", () => sky.Enabled, value => sky.Enabled = value),
            new ToggleRow("Volumetric clouds", () => sky.Volumetrics?.CloudsEnabled == true,
                value =>
                {
                    if (value) sky.Enabled = true;
                    Edit(volumetrics => volumetrics with { CloudsEnabled = value });
                }),
            new ToggleRow("Light shafts", () => sky.Volumetrics?.LightShaftsEnabled == true,
                value => Edit(volumetrics => volumetrics with { LightShaftsEnabled = value })),
            ..(settings is null ? [] : new EditorRow[]
            {
                new NumberRow("Coverage", () => sky.Volumetrics!.Coverage, value => Edit(old => old with { Coverage = value }), 0, 1, .025f),
                new NumberRow("Density", () => sky.Volumetrics!.Density, value => Edit(old => old with { Density = value }), 0, 2, .025f),
                new NumberRow("Altitude", () => sky.Volumetrics!.Altitude, value => Edit(old => old with { Altitude = value }), .25f, 64, .1f),
                new NumberRow("Thickness", () => sky.Volumetrics!.Thickness, value => Edit(old => old with { Thickness = value }), .1f, 24, .1f),
                new NumberRow("Cloud scale", () => sky.Volumetrics!.CloudScale, value => Edit(old => old with { CloudScale = value }), .25f, 4, .05f),
                new NumberRow("Wind speed", () => sky.Volumetrics!.WindSpeed, value => Edit(old => old with { WindSpeed = value }), 0, 2, .025f),
                new NumberRow("Wind direction (°)", () => sky.Volumetrics!.WindDirection, value => Edit(old => old with { WindDirection = value }), 0, 360, 1),
                new NumberRow("Cloud seed", () => sky.Volumetrics!.Seed, value => Edit(old => old with { Seed = (int)value }), -1_000_000, 1_000_000, 1),
                new NumberRow("Shaft strength", () => sky.Volumetrics!.ShaftStrength, value => Edit(old => old with { ShaftStrength = value }), 0, 2, .025f)
            }),
            ..(settings is null ? [] : SunRows())
        ];

        EditorRow[] SunRows()
        {
            if (Scene.Lighting is { Enabled: true } rig && rig.DirectionalLights.FindIndex(light => light.Enabled) is var index && index >= 0)
            {
                var sun = rig.DirectionalLights[index];
                return [new ActionRow("Atmosphere sun", () => $"{sun.Name} · Edit", () =>
                {
                    _lightingPage = LightingPage.DirectionalLights;
                    _selectedDirectionalLight = index;
                    _scrollRows[_page] = 0;
                    BuildSettings();
                })];
            }
            if (Scene.HasOcean) return [new TextRow("Sun", () => "Adjust on the Ocean tab")];

            return
            [
                new NumberRow("Sun elevation (°)", () => sky.Volumetrics!.SunElevation, value => Edit(old => old with { SunElevation = value }), -12, 89, 1),
                new NumberRow("Sun azimuth (°)", () => sky.Volumetrics!.SunAzimuth, value => Edit(old => old with { SunAzimuth = value }), 0, 360, 1),
                new NumberRow("Sun intensity", () => sky.Volumetrics!.SunIntensity, value => Edit(old => old with { SunIntensity = value }), 0, 4, .05f)
            ];
        }

        void Edit(Func<StudioVolumetricSettings, StudioVolumetricSettings> change)
        {
            var previous = sky.Volumetrics;
            sky.Volumetrics = change(previous ?? new StudioVolumetricSettings { CloudsEnabled = false, LightShaftsEnabled = false });
            if (previous is null) BuildSettings();
        }
    }
}

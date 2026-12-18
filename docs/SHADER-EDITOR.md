# Shader editor

Open the native editor from a running Windows Project-Z application:

```csharp
var session = ProjectZ.Shaders.ShowEditor();
```

The **Project Z Application (Windows)** sample has a **Shader Editor** button. Its Tetris board shows the latest shader when you click **Run** in the editor. **Reset effect** restores the board's original appearance. The sample's **Theme** button switches the shared palette while both windows are open.

## Authoring

- **Simple** organizes shaders into Color and Alpha channel stacks. Add an input image, color or scalar value, gradient, checkerboard, or noise. Layers can be enabled, reordered, blended and adjusted independently. The inspector has Studio number controls and RGBA/hex color controls.
- **Advanced** opens the same graph on a node canvas. Search the palette or press **Space**, connect compatible ports, and wire the result to **XAML Output**. Use the wheel to zoom, right-drag to pan, **F** to frame, and **Alt-click** to disconnect an input. Math, channel, UV, time, procedural and custom HLSL expression nodes are available. Simple mode preserves advanced subgraphs it cannot represent as layers.
- **Presets** opens a searchable library of editable graphs. The gallery shows 84 pixel effects and eight materials in the standalone editor. Hosted editors restrict the list to the supported graph type. Select **New** for the 20 audio-reactive generators. Search by name, category or description, mark favorites, or revisit recently loaded presets. Select a card to see it in motion, press **F11** to expand the preview and **Esc** to return. Choosing a card leaves the draft untouched. Double-click or choose **Use preset** to load it.
- **Run** or **Ctrl+Enter** compiles the shader and applies it to the native preview. **Live Apply** starts enabled and remembers your preference. Disable it to review edits before you apply them. An invalid edit keeps the last successful result visible. Use **Load image** to provide a preview input and **Play time** for time-dependent effects. **Diagnostics** shows the compiler output.
- **Save** writes the editable `.pzshader` graph. **Save .fx** exports HLSL source. **Save .mgfx** compiles and exports bytecode for the running application's DirectX backend.

The editor uses the host's `WindowAppearance.Default` unless you pass a separate appearance controller to `ShowEditor`. Updates to its palette, background opacity and DWM blur are applied to an already-open editor. The shell, channel editor, and graph panels are native Project-Z XAML views.

## Working with generators

The gallery uses a repeatable demo signal. A running application supplies its own audio. In the controls, choose standalone output, composite over the input, or export with transparency. Adjust the bass, mid, treble and onset sensitivities separately. Each input exposes its range and optional choices through `ShaderParameter`.

**Loop and rhythm** sets the cycle duration (16 seconds by default at Speed 1), motion strength, palette drift and beat drive. A smooth overlap joins the end of each procedural cycle to its beginning. Turn down **BeatDrive** to reduce the automatic movement. Each preset also exposes a **Beat motion** phase in radians. Animate that value to advance its own design, such as tunnel twist, ink curl or petal opening. Live sound and simulated gas continue evolving independently of the procedural loop.

Nebula Simulator has three modes. **2D Parallax** uses layered noise. **Volumetric** marches a camera ray through a shaded gas volume. **Physics Simulation** advances a 128 × 128 velocity, density and heat field at 30 steps per second. Use the seed and gas controls to change the initial state and injection. Higher quality settings increase sampling or solver work. A long jump may need to reconstruct simulation steps.

## Apply a result at runtime

Consume the latest successful Run on the application's update or render thread:

```csharp
XamlNativeEffect effect = null;
if (session.TryTakeEffect(ref effect))
{
    var previous = element.VisualEffect;
    element.VisualEffect = effect;
    // Dispose the previous effect when this element owns it.
    previous?.Dispose();
}
```

`session.Close()` closes the editor when its owner is disposed. `session.Completion` reports shutdown or startup failure. The window close button and Alt+F4 prompt when the graph has unsaved changes. A host can pass an existing `.pzshader` path to `ShowEditor`.

## Reuse an authored graph

Use `session.TryTakeGraph(ref graphJson)` with a string initialized to `null` to consume the graph that produced the latest successful **Run**. Graph and visual-effect results can be consumed independently. The graph contains at most 256 KiB of UTF-8 JSON. An oversized graph can still produce an XAML effect.

`Shaders.ShowEditorForGraph(graphJson)` opens a draft of the graph. **Save** prompts for a destination. To compile the graph for a D3D11 video pipeline, pass `ShaderDocument.Parse(graphJson)` to `ProjectZ.ShaderEditor.ShaderGenerator.GenerateVideoShader`. The pixel entry point is `ProjectZVideoShader`. Supply the premultiplied source texture at `t0`, the sampler at `s0`, and a 16-byte `b0` constant buffer holding time, inverse texture dimensions and padding in that order. The output is premultiplied RGBA.

Use `ShowEditorForVideoGraph` or `ShowSurfaceEditorForGraph` when the graph belongs to a host project. **Apply** returns the graph for host validation. The host calls `AcknowledgeGraph` with the exact accepted string or `RejectGraph` with the validation message. On acknowledgment the editor marks that revision applied. **Export graph** writes a reusable copy.

## Video controls and audio inputs

Use `Shaders.ShowVideoPresetBrowser(graphJson, appearance)` to start directly in the video gallery. The owned-window variant also takes the owner handle and title. The worker delivers graph updates through the same acceptance protocol as manual Apply. Acknowledge only the graph you accepted.

- `ShaderGenerator.GetVideoAutomationParameters` reports up to 64 slots. Identify a value by node ID and component index within each pass. Rebuild the slot map after graph edits. In HLSL, b1 holds a 16-byte enable header (uint 1 plus padding) followed by 64 floats. `GenerateVideoShader` falls back to authored values when disabled. `GenerateBoundVideoShader` requires the host to populate all named values on every draw and keeps the program identical when only those values change.
- `SurfaceMaterials.GenerateAutomatableHlsl` enables the optional b1 interface for material hosts. `GenerateHlsl` still embeds constants.
- For graphs using `ShaderGenerator.UsesAudio`, upload `ShaderAudioFrame.Values` at b2. The 1,896 floats contain four levels (bass, mid, treble and onset), 96 logarithmic bins, 128 signed samples per stereo channel and 16 rows of 96 historical bins, newest first. At `MotionOffset`, append accumulated low-band travel (radians), a kick envelope, accumulated mid/high travel (radians) and a high-band envelope. Use a prefix integral for both travel values to preserve motion when seeking. Bind the current `FloatCount` even if the optional motion data is zero. Supply zeroes for silence. For compiled XAML effects set `XamlNativeEffect.AudioFrame`.
- For physics, call `NebulaSimulation.Render` with the editable JSON, current parameter array, local time and a unique stream ID per instance and simulation revision. The two callbacks recover parameter and audio values at a given local second for seek and replay. Upload a returned RGBA32F field at t1, and release the stream when finished.

The thumbnail atlas is a checked-in editor resource. To regenerate it after editing a preset, use the DirectX 11 ShaderEditor test executable with `--render-atlas <absolute-output-directory>` and an absolute `PROJECTZ_PRESET_TEST_STAGE` directory. Review the generated PNG and fingerprints together. Run the normal shader tests to validate the atlas and `--check-gallery` for the native UI probe.

## Assign a 3D surface material

```csharp
var material = new SurfaceMaterial3D
{
    ShaderGraph = SurfaceMaterials.CreatePreset("clear-water").ToJson()
};
string source = material.GenerateShaderSource();
```

Use `ProjectZ.Shared.Drawing.ThreeD.SurfaceMaterial3D` to hold the graph and `ProjectZ.ShaderEditor.SurfaceMaterials` to create presets. The material validates and snapshots its graph on assignment. Its HLSL exposes `EvaluateSurfaceMaterial(uv, time)`, which returns linear base color, absorption and emission, roughness, metallic, transmission, index of refraction, normal strength and ambient occlusion. The caller's DirectX renderer supplies geometry, lighting, scene color and depth. A material without a graph uses the existing diffuse data.

Simple and Advanced edit the same nodes. When an Advanced connection drives a channel, Simple displays its linked status. Clear Water defaults to an index of refraction of 1.333 with transmission and ambient occlusion enabled. The other material presets cover Pool Water, Ocean Water, Murky Water, Glass, Glazed Ceramic, Brushed Metal and Matte Paint.

## Use an exported effect in XAML

Place the `.mgfx` next to the view loaded by `SceneXamlParser.ParseFile`, or copy it to the application's output directory. Use bytecode built for the same DirectX backend as the application.

```xml
<Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
    <Border.Effect>
        <CompiledShaderEffect Source="Effects/Tint.mgfx" />
    </Border.Effect>
</Border>
```

For code-created elements or generated XAML factories, assign `XamlNativeEffect.FromCompiledShader(File.ReadAllBytes(path))` to `VisualEffect`.

The Windows x64 editor ships with the pinned MonoGame compiler and uses the installed .NET 8 Desktop Runtime. Keep the Project-Z assemblies, worker runtime configuration, and `ProjectZ.ShaderCompiler` directory alongside the application.

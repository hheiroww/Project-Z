# Project-Z 2026.12.18.2

The GitHub and NuGet READMEs now show heirowSnap with 33% window background opacity and 75% blur alongside five VST3 editors. This documentation release keeps the rendering and audio-reactive shader features of 2026.12.18.1.

## 2026.12.18.1

- All 20 generators now cycle continuously. Set the loop length, flow strength, evolving palette and beat response. Each preset has a distinct phase input that advances one of its own controls as the music plays.
- Hosts can send accumulated audio motion in the last four floats of the extended audio buffer. The camera stays at the authored zoom.

## 2026.12.17.2

- Browse rendered previews of 84 pixel shaders and eight surface materials. Filter new releases, favorites and recent choices, then audition a single animated graph before loading it.
- Twenty editable generators support audio input. Nebula Simulator includes parallax, volumetric flight and a deterministic fluid simulation.
- Live Apply is on by default. A video host can bind editable parameters on pixel and material shaders and supply stereo audio, spectrum history and simulation frames. See [Shader editor](SHADER-EDITOR.md).

## 2026.12.17.1

- Repeated vector text measurements and ordinary pointer hit tests avoid per-call allocations. Monochrome text meshes use less memory.
- Scene drawing skips duplicate visibility checks and creates offscreen render targets on demand. The animation and device quality paths do less work per frame.
- Desktop backdrops skip both Gaussian passes at zero blur while preserving tint and noise.
- Windows ignores duplicate client-size notifications caused by resizing the backbuffer. The shader editor and Tetris sample keep a steady timer while rendering.

## 2026.12.13.1

- Windows applications can select DirectX 12, Vulkan, DirectX 11, or OpenGL automatically at startup.
- Windows desktop capture creates output-duplication sessions off the render thread to keep the first frames responsive.
- Text controls support native double-click word selection and Shift extension. Applications forwarding pointer input can pass the click count and Shift state to `SceneManager`.
- Large scenes can load content incrementally, and the editable shader catalog includes motion shutter, Kick Twitch, and IFS fractal presets.
- Linux and macOS packages use verified OpenGL shaders.

## 2026.12.10.1

- Windows, Linux and macOS packages provide native .NET 11 builds alongside their existing compatibility targets.
- New desktop templates and the standalone diagnostics observer target .NET 11.

## Previous release

- Windows apps that use ProjectZ.Diagnostics share one observer within the same user session and elevation level. The observer closes after the last registered app exits and restarts on demand.
- The shared observer preserves separate crash logs and dumps for each application. Update the ProjectZ runtime and optional ProjectZ.Diagnostics sidecar together.

This release retains the desktop blur, rendering, physics, animation import, and cross-platform improvements shipped in 2026.11.20.1. The runtime packages and Visual Studio template extension use the same framework version.

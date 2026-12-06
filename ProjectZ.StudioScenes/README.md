# ProjectZ.StudioScenes

Share a terrain, imported 3D model, or combined scene between Project-Z hosts. The renderer accepts explicit time in seconds so preview, seeking, and export can sample the same pose.

A **.pzscene3d** file stores edited settings in versioned JSON. It carries the terrain seed, relief, noise and water parameters, camera, model placement, animation selection, playback options, and an optional two-bone IK chain. The manifest references model files.

- Place the model beside the scene file or in a subfolder. The manifest records its relative path. Transfer the scene and its assets together.
- Project-Z Model Import reads OBJ, FBX, glTF, GLB, and Collada. An imported rig can sample its embedded clips or use a bind pose. IK applies to a directly parented three-joint chain in model-space units.
- GLB can carry geometry, animation, and textures in one file. If the model uses external dependencies, retain its sidecar layout and use models you trust. External textures follow the model importer's normal resolution rules.
- The renderer works independently of a window and graphics device. It produces premultiplied BGRA pixels over a transparent background. Enable the two-color sky gradient to fill that background. Each playback or export worker should own its renderer.
- A host can supply normalized audio levels and onset strength through the `StudioSignal` record. Matching settings, time, and signal produce the same render in either host.

```csharp
using ProjectZ.StudioScenes;

var scene = StudioSceneFile.Load(path);
var modelFile = StudioSceneFile.ResolveModelPath(path, scene);
using var renderer = new StudioSceneRender(scene, modelFile);
var bgra = renderer.CopyFrame(1280, 720, 1.25);
```

Applications building the Project-Z dependency from source can pass `StudioScenesProjectZRoot` to the Studio Scenes project. It must point to the source checkout used for the host's Project-Z runtime and Model Import assemblies.


## Terrain resolution and materials

The terrain grid controls geometric detail. It accepts 9 to 257 samples per side, with 65 as the default. The upper limit is 66,049 vertices and 131,072 land triangles. The material map has its own setting from 64 to 1024 samples per side, with 256 as the default. The animated water grid is limited to 65 samples per side.

Sand, soil, grass, rock, and snow generate from the scene seed and world coordinates. Altitude and steepness drive the blend between layers. Use material texture strength to mix the generated palette into the broad land colors. Use texture scale to change the detail size in world units.

The Coastal, Temperate, Highland, Alpine, and Arid altitude presets fill in editable height and slope thresholds. Snow can be disabled independently. A scene created before materials were added uses the default material values when opened. A scene file stores these settings without separate texture images.

## Endless worlds and camera animation

Enable Endless terrain to travel beyond the island's original bounds. The seed and world coordinates define each chunk, including its edge heights, normals, material samples, and animated water phases. Revisiting a location at the same scene time and signal reproduces the frame. The water combines seeded spatial variation with continuous time and audio inputs.

Fog blends distant ground and water into the sky or transparent background. The CPU renderer reuses chunk topology, skips water under dry ground, and caches the rendered land and depth at a fixed camera. Active camera movement and higher geometry or material resolutions require more CPU time. The surrounding host still needs its own supported graphics backend.

Choose Flythrough, Orbit, or Keyframes on the Path page. The beat grid snaps authored keys. Playback interpolates camera orientation, position, zoom, and field of view between those keys. When a host supplies track tempo or beat position, Sync to track lets the camera follow it.

## Lighting and atmosphere

Open **Lighting** to set ambient strength and exposure or add up to four colored directional lights. Each light has a stable automation slot, heading, elevation, intensity, and shadow switch. New landscapes start with a sun and a lower ambient fill. Saved scenes with no authored lighting rig use their original lighting.

Terrain and model scenes trace short rays through the raster depth buffer for contact shadows, reflections, and one indirect bounce. The renderer samples at reduced resolution and filters across nearby pixels with similar depth. These rays use visible geometry, and reflections that leave the frame sample the sky. Choose Fast for preview, Balanced or High for more samples, or Disabled for direct lighting alone.

**Clouds and shafts** gives the scene a moving volume with adjustable coverage, density, altitude, thickness, and wind. Light scatters through the atmosphere and is attenuated as it travels through the clouds. Independent cloud and shaft controls let you tune the result. Terrain and model views composite the volume using scene depth, and the ocean also samples the volume for reflected light. The first enabled directional light drives the ocean sun and the atmosphere when a lighting rig is active.

## Open ocean

Choose **Open ocean** in the 3D Scene Editor or start with `StudioScene.CreateOcean()`. Preview and export share the Direct3D 11 compute pipeline for four directional wave cascades, a two-dimensional inverse FFT, choppy displacement, and Jacobian foam. The water shader uses Fresnel reflection, Beckmann sunlight, and crest scattering. The **Ocean** tab exposes FFT resolution, wind, depth, foam, audio response, eye height, sun, cloud coverage, and atmospheric haze. The software fallback uses the same scene settings when a supported device is unavailable.

Hosts that already own a Direct3D 11 device can use `TryRenderOceanTexture` on the render worker. It produces a shader-readable premultiplied RGBA8 texture on that device. Hosts that composite into a BGRA buffer can use `Render` or `CopyFrameTo`. Capture waits for the first shader compile. Interactive preview remains responsive while the shaders compile. GPU wave phases use absolute scene time and repeat every 200 seconds. Backward and discontinuous seeks rebuild the foam field.

New oceans start with clear coastal water and a camera pitched down enough to see the floor through the waves. The **Ocean** tab offers **Clear coast** and **Deep ocean** optics presets. Clarity changes how quickly the water absorbs and scatters light, subsurface scattering controls light returned by the water volume, and refraction index controls how much the underwater image bends. Seabed relief changes underwater geometry. These presets change the water depth and optics and retain the authored camera and wind. Saved scenes continue to use their authored depth.

The renderer balances transmitted light against angle-dependent dielectric reflection. Refracted rays sample the seabed, and wavelength-dependent attenuation reduces its visibility as the light path grows. Downwelling light illuminates the water volume and the back of raised crests. This is optical transmission through the scene's water. Ocean surface pixels remain opaque in the exported layer, and disabling the sky keeps sky pixels transparent.

The spectral and lighting methods adapt [Garrett Gunnell’s Water](https://github.com/GarrettGunnell/Water) and [Ivan Pensionerov’s FFT Ocean](https://github.com/gasgiant/FFT-Ocean). See `LICENSE.Water.txt` and `LICENSE.SharpDX.txt` for MIT notices.

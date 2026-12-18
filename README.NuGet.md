![Project Z](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/branding/project-z-icon.png)

# Project Z

**Familiar XAML. Native graphics. Expressive desktop UI.**

From 2026.11.1.1, the base runtime excludes native crash capture, Assimp model importing, WebView2 hosting and XAML compiler tools. Install those features only when needed; networking apps reference SocketJack directly. [Packages and migration](https://github.com/hheiroww/Project-Z/blob/master/docs/MODULAR-PACKAGES.md).

Build desktop tools, creative applications and game interfaces with a GPU-rendered scene system, native Windows integration and a WPF-inspired programming model.

[![NuGet](https://img.shields.io/nuget/v/ProjectZ?color=21c982&logo=nuget)](https://www.nuget.org/packages/ProjectZ)
[![Build](https://github.com/hheiroww/Project-Z/actions/workflows/dotnet.yml/badge.svg)](https://github.com/hheiroww/Project-Z/actions/workflows/dotnet.yml)

[Get started](#get-started) · [VST3 gallery](#vst3-gallery) · [Documentation](#documentation) · [Visual Studio templates](https://github.com/hheiroww/Project-Z/blob/master/ProjectTemplate/VS2026/README.md)

[![heirowSnap showing an animated ringed planet, a multitrack timeline and heirowEQ in the track effects](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowsnap-projectz.png)](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowsnap-projectz.png)

*heirowSnap 26.12.20 · Aurora Signal. The video editor uses 33% window background opacity and 75% blur. The Soundtrack layer hosts heirowEQ.*

## Get started

Add the framework to a Windows .NET 11 project:

```powershell
dotnet add package ProjectZ --version 2026.12.18.2
```

For a ready-to-run C# or Visual Basic starter, [download the Visual Studio 2026 templates](https://github.com/hheiroww/Project-Z/releases/latest/download/ProjectZ.VisualStudio2026.vsix). Install the **.NET desktop development** workload and **.NET 11 SDK**, install the VSIX, then search **Project-Z** in **File → New → Project**.

Install the single template extension from the [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=SocketJack.ProjectZVisualStudio2026).

For Windows, choose **Project-Z Desktop** for a code-first app, or **Project-Z XAML Desktop** for a native app paired with a **Visual Studio XAML designer project**. Save the shared XAML and code-behind, then build: conversion runs automatically. Both languages include the **portable WPF project converter**, build-time settings, and **DirectX 12**, **DirectX 11** and **OpenGL** configurations. [Template setup, designer workflow and conversion utility](https://github.com/hheiroww/Project-Z/blob/master/ProjectTemplate/VS2026/README.md).

Desktop blur now uses a shared Gaussian shader on DX12, DX11 and OpenGL, with native host-window exclusion and managed X11 setup. [Desktop blur](https://github.com/hheiroww/Project-Z/blob/master/docs/DESKTOP-BLUR.md) · [Platform integration pathways](https://github.com/hheiroww/Project-Z/blob/master/docs/PLATFORM-PATHWAYS.md).

Linux and macOS applications use the new `ProjectZ.Linux` and `ProjectZ.macOS` packages with MonoGame DesktopGL. [Platform features, source builds and packaging](https://github.com/hheiroww/Project-Z/blob/master/docs/DESKTOPGL.md).

## VST3 gallery

**heirowEQ** draws the stereo spectrum behind eight draggable filter nodes. The white curve shows how the filters combine. Switch to Dynamics for level matching and three-band compression.

[![heirowEQ showing the Prism lift preset, a live stereo spectrum and eight EQ nodes](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heiroweq-projectz.png)](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heiroweq-projectz.png)

Select an editor to view it at full size.

| heirowGranulizer · Glass Tone | heirowVisualizer · Nebula Simulator |
| --- | --- |
| [![Granular instrument with sample and grain controls](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowgranulizer-projectz.png)](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowgranulizer-projectz.png) | [![Nebula Simulator visualizer with volumetric rendering and audio-reactive shader controls](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowvisualizer-projectz.png)](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowvisualizer-projectz.png) |
| **heirowCrowdShout · Front Row** | **heirowCollab · Daybreak** |
| [![Crowd instrument and performance controls](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowcrowdshout-projectz.png)](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowcrowdshout-projectz.png) | [![Project artwork, an audio preview and a discussion in the Daybreak demo](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowcollab-projectz.png)](https://raw.githubusercontent.com/hheiroww/Project-Z/master/Images/showcase/heirowcollab-projectz.png) |

## What you can build

| Capability | Included |
| --- | --- |
| **Native rendering** | DX12 scenes, reusable render targets, vector curves and configurable antialiasing. |
| **XAML interfaces** | Layout panels, resources, styles, C#/VB code-behind conversion and native scene generation. |
| **Windows glass** | DWM blur, background transparency, custom window chrome and shared tool windows. |
| **Text and input** | Compiled free vector fonts, system color emoji, selection, editable text, offline spelling and keyboard navigation. |
| **Effects and motion** | GPU blur, shadows, gradients, transforms, storyboards and input triggers. |
| **Media and creative tools** | Inline audio/video, 3D surfaces, separate VST/sample projects. |

The framework package includes native XAML code generation, the internal model importer and a self-contained diagnostics observer. The heirowSnap app, VST plugin and demos are separate projects.

## Bring your XAML

Keep your markup, resources and C# or VB code together. Generate native scenes during the build, or import supported views explicitly. Existing manual ports can keep conversion disabled; original sources remain editable.

[Native scene setup and examples](https://github.com/hheiroww/Project-Z/blob/master/docs/BUILD-TIME-XAML.md) · [Build-time XAML conversion](https://github.com/hheiroww/Project-Z/blob/master/docs/BUILD-TIME-XAML.md) · [Implementation guide](https://github.com/hheiroww/Project-Z/blob/master/docs/GETTING-STARTED.md)

## Build from source

```powershell
dotnet restore "Project Z Windows.vbproj"
dotnet build "Project Z Windows.vbproj" -c Release -p:UseLocalSocketJack=false
```

The DX11 fallback is available with `-p:ProjectZGraphicsBackend=DirectX11`; use `OpenGL` for the OpenGL backend. [Examples and solution projects](https://github.com/hheiroww/Project-Z/blob/master/docs/GETTING-STARTED.md#explore-the-solution).

For Windows, Linux and macOS, use the **Project-Z Cross-Platform Desktop** templates (C# or VB) or the **Cross-Platform Scene XAML** template (C#). The [latest framework release](https://github.com/hheiroww/Project-Z/releases/latest) provides one [installable Visual Studio VSIX](https://github.com/hheiroww/Project-Z/blob/master/ProjectTemplate/VS2026/README.md) containing all seven templates, pinned to **2026.12.18.2**.

## Documentation

- [Feature reference](https://github.com/hheiroww/Project-Z/blob/master/docs/FEATURES.md)
- [Native scene XAML](https://github.com/hheiroww/Project-Z/blob/master/docs/BUILD-TIME-XAML.md) and [build-time conversion](https://github.com/hheiroww/Project-Z/blob/master/docs/BUILD-TIME-XAML.md)
- [Visual Studio 2026 templates](https://github.com/hheiroww/Project-Z/blob/master/ProjectTemplate/VS2026/README.md)
- [Offline spelling and custom dictionaries](https://github.com/hheiroww/Project-Z/blob/master/docs/Spellchecking.md)
- [Selectable and read-only text](https://github.com/hheiroww/Project-Z/blob/master/docs/TEXT-SELECTION.md)
- [Third-party notices](https://github.com/hheiroww/Project-Z/blob/master/THIRD-PARTY-NOTICES.md)

## Current release

**2026.12.18.2** adds the desktop and VST3 gallery. It includes the continuously animated audio-reactive generators from **2026.12.18.1**, the shader browser from **2026.12.17.2** and the text, hit testing and blur improvements from **2026.12.17.1**.

### Earlier releases

**2026.12.10.1** keeps the desktop backdrop responsive while windows move and resize, reuses capture buffers, and exposes `DesktopBackdrop.RenderRevision` for applications that throttle idle drawing. [Desktop blur and host integration](https://github.com/hheiroww/Project-Z/blob/master/docs/DESKTOP-BLUR.md).

**2026.10.26.1** preserves antialiasing when reactive native effects activate, and fixes shutdown after the game host releases its window. The shared scene manager detaches from its original window safely, including repeated disposal. Applications receive the shutdown fix when rebuilt with this framework; no application-specific exception suppression is required. DX11 and DX12 GPU checks cover hover transitions and cleanup after the run loop.

**2026.10.28.1** makes native dropdowns reuse their row tree, batch layout and update only changed highlights. Configure popup-only blur with `DropDownBackgroundBlur` (unset inherits `BackgroundBlur`; zero disables it), including native XAML style setters. Foreground text stays sharp. The DX11 offscreen probe passed 34 behavior/pixel checks; a 160-entry warm reopen measured 27.43 ms to 3.72 ms p50 at unchanged effective AA/AF. [API and measurement details](https://github.com/hheiroww/Project-Z/blob/master/tests/FloatingControls/README.md).

**2026.10.25.2** makes **Project Properties → Project-Z → Rendering quality** apply to native `Game`/`SceneManager` applications, including both desktop and XAML templates. The default **4x AA** and **16x anisotropic filtering** take effect without quality assignments in application code or generated WPF startup. Explicit runtime quality changes remain supported. Existing DX12 apps can update their `ProjectZFrameworkVersion` pin; DX11/OpenGL apps also need the matching updated `ProjectZ/Runtime` assemblies from the new template. [Graphics quality](https://github.com/hheiroww/Project-Z/blob/master/docs/GRAPHICS_QUALITY.md) · [Package versions](https://www.nuget.org/packages/ProjectZ#versions-body-tab).

## Support

[Support Project Z](https://github.com/hheiroww/Project-Z/blob/master/SPONSORING.md) through optional GitHub sponsorship.

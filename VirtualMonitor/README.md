# Project-Z Virtual Monitor

An application supplies a rendered frame and gets a stable, fixed-size BGRA32
surface for a renderer or encoder. An optional preview can use a lower resolution
and frame rate. The component has no window capture, input, audio or networking
APIs. It does not register a system display or move windows.

Reference `ProjectZ.VirtualMonitor.csproj` from a .NET 8 or later application.
The module is independent of the graphics backend and has no external dependencies.

```csharp
using ProjectZ.Displays;

using var display = new VirtualMonitor(1280, 720);
long previewVersion = 0;
byte[] preview = new byte[320 * 180 * 4];

// For each completed, tightly packed opaque BGRA32 frame
byte[] pixels = display.Present(frameBytes, sourceWidth, sourceHeight);
renderer.Draw(pixels, display.Width, display.Height);

// From a preview timer, including on a separate thread
if (display.TryCopyPreview(preview, 320, 180, ref previewVersion))
    thumbnail.Draw(preview, 320, 180);
```

Use one producer per display. The returned pixels are borrowed and valid only
until the next presentation or disposal. Consume them synchronously or make an
independent copy. The display preserves native pixels, scales oversized content
down proportionally, and centers the result over opaque black borders. Each
dimension must be in the range 1 to 8192.

Use a fresh display for each session. When sharing, require explicit approval,
provide a visible preview and stop control, then stop the producer, dispose the
display and clear any copies when approval ends. Each preview reader should
start with a version of zero and clear its own buffer on disposal.

Run `dotnet run --project tests/VirtualMonitor/VirtualMonitorChecks.csproj`
from the repository root for offline checks with generated pixel data.

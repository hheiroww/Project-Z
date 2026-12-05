# Compiled free vector font

Default text uses ProjectZ Sans outlines compiled into ProjectZ.VectorText.dll.
The old Microsoft font atlases and SpriteFont generation inputs are removed.

See [provenance, license and regeneration](../../ThirdParty/ProjectZSans/README.md).
The Rebuild.ps1 compatibility entry point requires a temporary cache directory
outside the repository and invokes the pinned Python outline generator.

Roboto Thin and Light are bundled as [licensed vector maps](../../ThirdParty/Roboto/README.md). Use `ContentContainer.SystemFontName("Roboto", 100, points)` for Thin or weight `300` for Light.

On Windows, convert a local `.ttf` or `.otf` to a portable Project-Z map and load it through the usual font registration.

```vb
Dim map = VectorFontMapConverter.Convert(sourceFont)
IO.File.WriteAllBytes(destinationMap, map)
content.LoadVectorFont("TitleFont", destinationMap, 28)
```

The converter preserves glyph contours, Unicode mappings and advances using the source font's default face. OpenType pair positioning and complex-script shaping are available through the original font-loading path. Use `CompiledFont.LoadMap` to read standalone maps and `GetContours` to lay out vector text in screen coordinates.

# Roboto vector maps

The bundled Roboto Thin (100) and Light (300) outlines are derived from the [Google Fonts Roboto variable font](https://github.com/google/fonts/blob/1c627bfa375fc51cf86fabeca4f6e08a95f0aa5c/ofl/roboto/Roboto%5Bwdth%2Cwght%5D.ttf). The maps are licensed under the [SIL Open Font License 1.1](OFL.txt). The license is also embedded in `ProjectZ.VectorText.dll`.

`Project Z Vector Text/Fonts` contains the generated outlines, Unicode mappings, advances and kerning. The bundled faces do not require an installed Roboto font. Both maps use the standard width axis value of 100.

To regenerate the maps, download the pinned TTF to a temporary directory outside the repository and run the generator with Python and `fonttools==4.53.1`.

```text
python tools/generate-roboto-maps.py /path/to/Roboto-variable.ttf
```

The generator verifies the upstream SHA-256 before writing either map.

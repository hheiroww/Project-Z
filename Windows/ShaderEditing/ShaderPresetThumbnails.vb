Imports Microsoft.Xna.Framework
Imports ProjectZ.ShaderEditor

Namespace Windows.ShaderEditing
    Friend Module ShaderPresetThumbnails
        Friend Const TileSize As Integer = 48
        Private Const Columns As Integer = 8
        Private Const Stride As Integer = TileSize + 2
        Private ReadOnly Background As New Color(12, 18, 29)

        Friend Function AtlasSize(count As Integer) As Point
            Return New Point(Columns * Stride, Math.Max(1, (count + Columns - 1) \ Columns) * Stride)
        End Function

        Friend Function TileBounds(index As Integer) As Rectangle
            Return New Rectangle((index Mod Columns) * Stride + 1, (index \ Columns) * Stride + 1, TileSize, TileSize)
        End Function

        Friend Function CreateAtlas(presets As IReadOnlyList(Of ShaderPreset)) As Color()
            Dim size = AtlasSize(presets.Count)
            Dim pixels(size.X * size.Y - 1) As Color
            For index = 0 To presets.Count - 1
                Dim tile = TileBounds(index)
                Dim preview = CreateTile(presets(index))
                ' Duplicate the tile edges into the gutter to keep linear filtering inside the swatch.
                For y = -1 To TileSize
                    Dim sourceRow = Math.Clamp(y, 0, TileSize - 1) * TileSize
                    Dim targetRow = (tile.Y + y) * size.X + tile.X
                    For x = -1 To TileSize
                        pixels(targetRow + x) = preview(sourceRow + Math.Clamp(x, 0, TileSize - 1))
                    Next
                Next
            Next
            Return pixels
        End Function

        ' The small swatches illustrate the authored colors and the preset's visual family.
        ' They are built once per editor without compiling or running dozens of full-size effects.
        Friend Function CreateTile(preset As ShaderPreset) As Color()
            Dim graph = preset.CreateDocument.Invoke()
            Dim seed = preset.Id.Aggregate(7, Function(value, character) (value * 31 + AscW(character)) Mod 4093)
            Dim values = graph.Nodes.FirstOrDefault(Function(node) node.Kind = "Color")?.Values
            Dim tint = If(values Is Nothing, New Color(91, 162, 237), New Color(CSng(values(0)), CSng(values(1)), CSng(values(2))))
            Dim light = Color.Lerp(tint, Color.White, 0.53F)
            Dim dark = Color.Lerp(Background, tint, 0.20F)
            Dim pixels(TileSize * TileSize - 1) As Color
            For y = 0 To TileSize - 1
                For x = 0 To TileSize - 1
                    Dim u = (x + 0.5F) / TileSize
                    Dim v = (y + 0.5F) / TileSize
                    Dim position As New Vector2(u - 0.5F, v - 0.5F)
                    Dim shade = If(graph.IsSurface, SurfaceSample(position, u, v, seed, preset.Id),
                        EffectSample(position, u, v, seed, preset.Category, preset.Id))
                    Dim midtone = Color.Lerp(dark, tint, Math.Clamp(shade * 1.65F, 0, 1))
                    pixels(y * TileSize + x) = Color.Lerp(midtone, light, Math.Clamp((shade - 0.42F) * 1.65F, 0, 1))
                Next
            Next
            Return pixels
        End Function

        Private Function SurfaceSample(p As Vector2, u As Single, v As Single, seed As Integer, id As String) As Single
            If id.EndsWith("-water", StringComparison.Ordinal) Then Return WaterSample(p, u, v, seed, id)
            Dim radiusSquared = p.LengthSquared() / 0.155F
            If radiusSquared >= 1 Then Return 0.05F + 0.09F * Checker(u, v)
            Dim normal As New Vector3(p.X * 2.54F, -p.Y * 2.54F, MathF.Sqrt(1 - radiusSquared))
            Dim diffuse = Math.Max(0.0F, Vector3.Dot(normal, New Vector3(-0.52F, 0.50F, 0.69F)))
            Dim highlight = Math.Max(0.0F, Vector3.Dot(normal, New Vector3(-0.30F, 0.28F, 0.91F)))
            Select Case id
                Case "glass"
                    Return 0.13F + 0.32F * Checker(u + p.X * normal.Z, v - p.Y * normal.Z) +
                        0.5F * MathF.Pow(1 - normal.Z, 2) + 0.5F * MathF.Pow(highlight, 48)
                Case "brushed-metal"
                    Return 0.18F + diffuse * 0.27F + 0.34F * MathF.Pow(highlight, 8) + 0.12F * Wave(v * 126 + seed)
                Case "matte-paint"
                    Return 0.2F + diffuse * 0.55F
                Case Else
                    Return 0.15F + diffuse * 0.43F + 0.46F * MathF.Pow(highlight, 30)
            End Select
        End Function

        Private Function EffectSample(p As Vector2, u As Single, v As Single, seed As Integer, category As String, id As String) As Single
            Dim phase = seed * 0.013F
            Dim radius = p.Length()
            Dim sample = DemoImage(u, v)
            Select Case category
                Case "Water"
                    Return WaterSample(p, u, v, seed, id)
                Case "Particles"
                    Return ParticleSample(u, v, seed, id) + 0.11F * (1 - v)
                Case "Terrain"
                    Dim ridge = Wave(22 * v + 9 * Wave(u * 7 + phase) + 3 * Wave(u * 17 + v * 11))
                    Return If(id = "lava-cracks" OrElse id = "topographic-lines", MathF.Pow(ridge, 10), 0.15F + ridge * 0.68F)
                Case "Grass"
                    Dim blades = Wave((u + 0.026F * Wave(v * 5 + phase)) * (113 + seed Mod 29))
                    Return 0.08F + v * 0.24F + 0.58F * MathF.Pow(blades, 8) * Wave(v * 14 + u * 7 + phase)
                Case "Specular", "Reflection"
                    Dim reflected = DemoImage(1 - u, v + 0.05F * Wave(u * 23 + phase))
                    Dim sweep = MathF.Pow(Wave(u * 10.5F - v * 5.2F + phase), 12)
                    Return If(category = "Reflection", 0.58F * reflected + 0.42F * sweep,
                              0.13F + 0.31F * sample + 0.64F * sweep)
                Case "Distortion"
                    Select Case id
                        Case "pixel-blocks" : Return DemoImage(MathF.Floor(u * 8) / 8, MathF.Floor(v * 8) / 8)
                        Case "glass-lens" : Return If(radius < 0.33F, DemoImage(0.5F + p.X * 0.65F, 0.5F + p.Y * 0.65F), sample)
                        Case "tape-jitter" : Return DemoImage(u + 0.14F * Wave(MathF.Floor(v * 17) + phase), v)
                        Case Else : Return 0.58F * sample + 0.34F * DemoImage(u + p.X * 0.24F, v)
                    End Select
                Case "Print and screen"
                    Dim dots = If(id = "halftone-dots", Wave(u * 72 + phase) * Wave(v * 72), Wave(v * 130 + phase))
                    Return (0.20F + 0.80F * dots) * sample
                Case "Color and light"
                    Select Case id
                        Case "neon-edges" : Return Math.Abs(sample - DemoImage(u + 0.025F, v + 0.025F)) * 2
                        Case "iris-vignette" : Return sample * Math.Clamp(1.35F - radius * 1.75F, 0, 1)
                        Case "soft-bloom" : Return 0.62F * sample + 0.48F * MathF.Exp(-9 * radius * radius)
                        Case Else : Return MathF.Pow(sample, 0.65F + 0.35F * Wave(phase))
                    End Select
                Case "Fractals"
                    Dim fold = p
                    For level = 0 To 4
                        fold = New Vector2(Math.Abs(fold.X) * 1.85F - 0.28F, Math.Abs(fold.Y) * 1.85F - 0.36F)
                        fold = Vector2.Transform(fold, Matrix.CreateRotationZ(0.14F + 0.42F * Wave(phase)))
                    Next
                    Return 0.14F + 0.78F * MathF.Exp(-17 * Math.Abs(fold.X * fold.Y))
                Case "Motion"
                    Dim trail = DemoImage(u - 0.12F * Wave(phase), v + 0.09F * Wave(phase * 2))
                    Return 0.38F * sample + 0.62F * trail
                Case Else
                    Dim contours = Wave(u * 16 + v * 11 + 9 * Wave(u * 8 - v * 7 + phase))
                    Dim detail = Wave(v * (19 + seed Mod 20) + 8 * Wave(u * 19 + phase))
                    Return 0.11F + 0.83F * contours * (0.38F + 0.62F * detail)
            End Select
        End Function

        Private Function WaterSample(p As Vector2, u As Single, v As Single, seed As Integer, id As String) As Single
            Dim phase = seed * 0.02F
            Dim flow = Wave(v * 27 + 4.8F * Wave(u * 13 - v * 8 + phase) + u * 11 + phase)
            Dim ripple = Wave(p.Length() * 64 + phase)
            Dim caustic = MathF.Pow(flow * Wave(u * 29 + 6 * Wave(v * 16 + phase)), 4)
            Select Case id
                Case "rain-rings", "surface-ripples" : Return 0.13F + 0.73F * MathF.Pow(ripple, 5)
                Case "waterfall" : Return 0.22F + 0.55F * Wave(u * 83 + v * 4 + phase) * Wave(v * 19 + u * 13)
                Case "shallow-caustics", "pool-water", "clear-water" : Return 0.16F + 0.22F * Checker(u + flow * 0.1F, v) + caustic
                Case Else : Return 0.12F + 0.46F * flow + 0.38F * caustic
            End Select
        End Function

        Private Function ParticleSample(u As Single, v As Single, seed As Integer, id As String) As Single
            Dim scaledX = u * 7, scaledY = v * 7
            Dim cellX = CInt(MathF.Floor(scaledX)), cellY = CInt(MathF.Floor(scaledY))
            Dim cell = seed + 17 * cellX + 29 * cellY
            Dim dx = scaledX - cellX - (0.22F + 0.56F * Wave(cell * 2.95F))
            Dim dy = scaledY - cellY - (0.22F + 0.56F * Wave(cell * 7.23F))
            If id = "windblown-rain" OrElse id = "welding-sparks" Then
                dx = (dx + 0.32F * dy) * 2.4F
                dy *= 0.48F
            End If
            Dim distance = MathF.Sqrt(dx * dx + dy * dy)
            If id = "ascending-bubbles" Then distance = Math.Abs(distance - 0.19F)
            Return MathF.Exp(-distance * (8 + seed Mod 8)) * (0.36F + 0.76F * Wave(cell * 0.71F))
        End Function

        Private Function DemoImage(u As Single, v As Single) As Single
            Dim disk = Math.Clamp((0.23F - Vector2.Distance(New Vector2(u, v), New Vector2(0.66F, 0.30F))) * 40, 0, 1)
            Dim hills = Math.Clamp((v - 0.57F + 0.16F * Wave(u * 10) + 0.10F * Wave(u * 24)) * 16, 0, 1)
            Return 0.17F + 0.58F * disk + 0.35F * hills + 0.14F * Wave(u * 12 + 6 * v)
        End Function

        Private Function Checker(u As Single, v As Single) As Single
            Return If((CInt(MathF.Floor(u * 7)) + CInt(MathF.Floor(v * 7))) Mod 2 = 0, 0.2F, 0.8F)
        End Function

        Private Function Wave(value As Single) As Single
            Return 0.5F + 0.5F * MathF.Sin(value)
        End Function
    End Module
End Namespace

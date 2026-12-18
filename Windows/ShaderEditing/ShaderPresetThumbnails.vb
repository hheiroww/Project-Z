Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.ShaderEditor

Namespace Windows.ShaderEditing
    ' The atlas is rendered by tests/ShaderEditor --render-atlas, using the same
    ' device effect, sample image and audio clock as the animated preview.
    Friend Module ShaderPresetThumbnails
        Friend Const TileWidth As Integer = 192
        Friend Const TileHeight As Integer = 108
        Friend Const SampleTime As Double = 2.4
        Private Const Columns As Integer = 8

        Friend Function AtlasSize(count As Integer) As Point
            Return New Point(Columns * (TileWidth + 2), Math.Max(1, (count + Columns - 1) \ Columns) * (TileHeight + 2))
        End Function

        Friend Function TileBounds(index As Integer) As Rectangle
            Return New Rectangle((index Mod Columns) * (TileWidth + 2) + 1,
                                 (index \ Columns) * (TileHeight + 2) + 1, TileWidth, TileHeight)
        End Function

        Friend Function LoadAtlas(device As GraphicsDevice) As Texture2D
            Using stream = GetType(ShaderPresetThumbnails).Assembly.GetManifestResourceStream("ProjectZ.ShaderEditing.PresetAtlas.png")
                If stream Is Nothing Then Return Nothing
                Return Texture2D.FromStream(device, stream)
            End Using
        End Function

        Friend Function SamplePixels(width As Integer, height As Integer, checker As Boolean) As Color()
            Dim pixels(width * height - 1) As Color
            For y = 0 To height - 1
                Dim v = (y + 0.5F) / height
                For x = 0 To width - 1
                    Dim u = (x + 0.5F) / width
                    If checker Then
                        pixels(y * width + x) = If((x \ 12 + y \ 12) Mod 2 = 0, New Color(25, 31, 43), New Color(39, 47, 63))
                        Continue For
                    End If
                    Dim distance = New Vector2((u - 0.65F) * width / height, v - 0.43F).Length()
                    Dim sky = Color.Lerp(New Color(23, 36, 92), New Color(244, 91, 115), v * 1.45F)
                    Dim pixel = Color.Lerp(sky, New Color(255, 184, 84), MathF.Exp(-distance * 5))
                    If distance < 0.22F Then pixel = Color.Lerp(New Color(255, 247, 183), New Color(252, 125, 73), v)
                    For i = 0 To 2
                        Dim ridge = 0.53F + 0.15F * i + 0.12F * MathF.Sin(u * (9 + i * 2) + i * 2) +
                            0.035F * MathF.Sin(u * 23 + i) + 0.019F * MathF.Sin(u * 53 + i * 17)
                        If v > ridge Then pixel = Color.Lerp(New Color(64, 139, 181), New Color(6, 16, 48), i / 2.0F)
                    Next
                    pixels(y * width + x) = pixel
                Next
            Next
            Return pixels
        End Function
    End Module
End Namespace

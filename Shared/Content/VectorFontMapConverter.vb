#If WINDOWS Then
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports Media = System.Windows.Media

Namespace [Shared].Content
    ''' <summary>Converts a local TrueType or OpenType face to a portable Project-Z outline map.</summary>
    Public NotInheritable Class VectorFontMapConverter
        Private Const DesignUnits As Integer = 2048
        Private Const MaximumFaceBytes As Integer = 32 * 1024 * 1024

        Private Sub New()
        End Sub

        Public Shared Function Convert(fontPath As String) As Byte()
            If String.IsNullOrWhiteSpace(fontPath) Then Throw New ArgumentException("Select a TTF or OTF file.", NameOf(fontPath))
            Dim path = IO.Path.GetFullPath(fontPath)
            Dim extension = IO.Path.GetExtension(path)
            If Not extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase) AndAlso
               Not extension.Equals(".otf", StringComparison.OrdinalIgnoreCase) Then
                Throw New InvalidDataException("Only TrueType (.ttf) and OpenType (.otf) font files can be converted.")
            End If
            If Not File.Exists(path) Then Throw New FileNotFoundException("Font file not found.", path)

            Dim font As New Media.GlyphTypeface(New Uri(path))
            If font.GlyphCount < 1 OrElse font.GlyphCount > UShort.MaxValue Then
                Throw New InvalidDataException("The font does not have a supported outline glyph count.")
            End If

            Using face As New MemoryStream(), writer As New BinaryWriter(face, Encoding.UTF8, leaveOpen:=True)
                writer.Write(CUShort(DesignUnits))
                writer.Write(CShort(Math.Round(font.Baseline * DesignUnits)))
                writer.Write(CShort(Math.Round((font.Baseline - font.Height) * DesignUnits)))
                writer.Write(CShort(0))
                writer.Write(CUShort(font.GlyphCount))
                For glyphId = 0 To font.GlyphCount - 1
                    WriteGlyph(writer, font, CUShort(glyphId))
                    If face.Length > MaximumFaceBytes Then Throw New InvalidDataException("The vector font map exceeds 32 MiB.")
                Next

                Dim characters = font.CharacterToGlyphMap.OrderBy(Function(item) item.Key).ToArray()
                writer.Write(CUInt(characters.Length))
                For Each entry In characters
                    writer.Write(CUInt(entry.Key))
                    writer.Write(entry.Value)
                Next
                ' GlyphTypeface provides individual outlines and advances. Pair positioning is not exposed.
                writer.Write(CUShort(0))
                writer.Flush()
                If face.Length > MaximumFaceBytes Then Throw New InvalidDataException("The vector font map exceeds 32 MiB.")

                Using output As New MemoryStream()
                    Using compressed As New GZipStream(output, CompressionLevel.Optimal, leaveOpen:=True),
                          header As New BinaryWriter(compressed, Encoding.UTF8, leaveOpen:=True)
                        header.Write(Encoding.ASCII.GetBytes("PZV1"))
                        header.Write(CUInt(face.Length))
                        header.Flush()
                        face.Position = 0
                        face.CopyTo(compressed)
                    End Using
                    Return output.ToArray()
                End Using
            End Using
        End Function

        Private Shared Sub WriteGlyph(writer As BinaryWriter, font As Media.GlyphTypeface, glyphId As UShort)
            Dim geometry = font.GetGlyphOutline(glyphId, DesignUnits, DesignUnits)
            Dim path = Media.PathGeometry.CreateFromGeometry(geometry)
            Dim transform = path.Transform.Value
            writer.Write(CUShort(Math.Round(font.AdvanceWidths(glyphId) * DesignUnits)))
            Using commands As New MemoryStream(), outline As New BinaryWriter(commands, Encoding.UTF8, leaveOpen:=True)
                Dim count As Integer = 0
                For Each figure In path.Figures
                    If figure.Segments.Count = 0 Then Continue For
                    outline.Write(CByte(0))
                    WritePoint(outline, transform, figure.StartPoint)
                    count += 1
                    For Each segment In figure.Segments
                        count += WriteSegment(outline, transform, segment)
                    Next
                    outline.Write(CByte(4))
                    count += 1
                Next
                If count > UShort.MaxValue Then Throw New InvalidDataException("An outline contains too many path commands.")
                outline.Flush()
                writer.Write(CUShort(count))
                commands.Position = 0
                commands.CopyTo(writer.BaseStream)
            End Using
        End Sub

        Private Shared Function WriteSegment(writer As BinaryWriter, transform As Media.Matrix, segment As Media.PathSegment) As Integer
            If TypeOf segment Is Media.LineSegment Then
                writer.Write(CByte(1))
                WritePoint(writer, transform, DirectCast(segment, Media.LineSegment).Point)
                Return 1
            End If
            If TypeOf segment Is Media.BezierSegment Then
                Dim curve = DirectCast(segment, Media.BezierSegment)
                writer.Write(CByte(2))
                WritePoint(writer, transform, curve.Point1)
                WritePoint(writer, transform, curve.Point2)
                WritePoint(writer, transform, curve.Point3)
                Return 1
            End If
            If TypeOf segment Is Media.QuadraticBezierSegment Then
                Dim curve = DirectCast(segment, Media.QuadraticBezierSegment)
                writer.Write(CByte(3))
                WritePoint(writer, transform, curve.Point1)
                WritePoint(writer, transform, curve.Point2)
                Return 1
            End If

            Dim points As Media.PointCollection
            Dim command As Byte
            Dim stride As Integer
            If TypeOf segment Is Media.PolyLineSegment Then
                points = DirectCast(segment, Media.PolyLineSegment).Points
                command = 1
                stride = 1
            ElseIf TypeOf segment Is Media.PolyBezierSegment Then
                points = DirectCast(segment, Media.PolyBezierSegment).Points
                command = 2
                stride = 3
            ElseIf TypeOf segment Is Media.PolyQuadraticBezierSegment Then
                points = DirectCast(segment, Media.PolyQuadraticBezierSegment).Points
                command = 3
                stride = 2
            Else
                Throw New InvalidDataException("The font contains an unsupported outline segment.")
            End If

            For i = 0 To points.Count - 1 Step stride
                writer.Write(command)
                For j = 0 To stride - 1
                    WritePoint(writer, transform, points(i + j))
                Next
            Next
            Return points.Count \ stride
        End Function

        Private Shared Sub WritePoint(writer As BinaryWriter, transform As Media.Matrix, point As System.Windows.Point)
            Dim mapped = transform.Transform(point)
            writer.Write(CSng(mapped.X))
            writer.Write(CSng(-mapped.Y))
        End Sub
    End Class
End Namespace
#End If

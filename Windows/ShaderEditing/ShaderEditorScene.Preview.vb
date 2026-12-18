Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.ShaderEditor
Imports ProjectZ.Shared.Drawing.UI.Advanced
Imports ProjectZ.Shared.Drawing.UI.Input
Imports ProjectZ.Shared.Drawing.UI.Primitives
Imports Forms = System.Windows.Forms

Namespace Windows.ShaderEditing
    Partial Friend NotInheritable Class ShaderEditorScene
        ' The gallery has its own image, clock and compiler. It never replaces the draft,
        ' changes its history, or sends a result through the editor's host channel.
        Private presetPreview, presetPoster As ImageElement
        Private presetSample, presetTransparent, presetCustomImage As Texture2D
        Private ReadOnly presetClock As New Stopwatch()
        Private ReadOnly presetEffects As New Dictionary(Of String, Byte())(StringComparer.Ordinal)
        Private previewPreset As ShaderPreset
        Private previewDocument As ShaderDocument
        Private ReadOnly presetAudio As New ShaderAudioFrame()
        Private previewCancellation As CancellationTokenSource
        Private previewCompile As Task(Of ShaderCompileResult)
        Private previewDue, nextPresetFrame As Long

        Private Sub InitializePresetInput()
            Const width = 384, height = 216
            presetSample = New Texture2D(graphicsDevice, width, height)
            presetSample.SetData(ShaderPresetThumbnails.SamplePixels(width, height, False))
            presetTransparent = New Texture2D(graphicsDevice, width, height)
            presetTransparent.SetData(New Color(width * height - 1) {})
            Find(Of ImageElement)("PresetChecker").LoadPixels(width, height, ShaderPresetThumbnails.SamplePixels(width, height, True))
            UpdatePresetInput()
        End Sub

        Private Sub PickPresetInput()
            Using dialog As New Forms.OpenFileDialog With {.Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff", .CheckFileExists = True}
                If dialog.ShowDialog(owner) <> Forms.DialogResult.OK Then Return
                Try
                    Dim replacement As Texture2D
                    Using inputStream = File.OpenRead(dialog.FileName)
                        replacement = Texture2D.FromStream(graphicsDevice, inputStream)
                    End Using
                    Dim old = presetCustomImage
                    presetCustomImage = replacement
                    If presetInput.Items.Count = 2 Then presetInput.Items = New List(Of String) From {"Sample image", "Transparent", "Custom image"}
                    presetInput.SelectedIndex = 2
                    UpdatePresetInput()
                    old?.Dispose()
                Catch ex As Exception
                    Find(Of TextElement)("PresetStatus").Text = "Could not open that image. Choose another file."
                    RequestRender()
                End Try
            End Using
        End Sub

        Private Sub UpdatePresetInput()
            Select Case presetInput.SelectedIndex
                Case 1 : presetPreview.Texture = presetTransparent
                Case 2 : presetPreview.Texture = presetCustomImage
                Case Else : presetPreview.Texture = presetSample
            End Select
            RequestRender()
        End Sub

        Private Sub StopPresetPreview()
            previewCancellation?.Cancel()
            previewDue = 0
            presetClock.Reset()
            previewPreset = Nothing
            previewDocument = Nothing
            presetPreview.VisualEffect?.Dispose()
            presetPreview.VisualEffect = Nothing
            presetPreview.isVisible = False
            presetPoster.isVisible = False
        End Sub

        Private Sub QueuePresetPreview(selected As ShaderPreset)
            If selected IsNot Nothing AndAlso selected Is previewPreset Then Return
            StopPresetPreview()
            Dim status = Find(Of TextElement)("PresetStatus")
            status.Text = ""
            Find(Of TextElement)("PresetClock").Text = ""
            presetViewport.isVisible = selected IsNot Nothing
            If selected Is Nothing Then Return
            previewPreset = selected
            presetPoster.Texture = presetAtlas
            presetPoster.SourceRectangle = ShaderPresetThumbnails.TileBounds(presetTileIndices(selected))
            presetPoster.isVisible = presetAtlas IsNot Nothing
            previewDocument = selected.CreateDocument.Invoke()
            Find(Of Button)("PresetPlay").Text = "Pause"
            status.Text = "Preparing preview…"
            previewDue = Stopwatch.GetTimestamp() + Stopwatch.Frequency \ 7
        End Sub

        Private Sub UpdatePresetPreview(now As Long)
            If previewCompile IsNot Nothing AndAlso previewCompile.IsCompleted Then
                Try
                    If Not previewCancellation.IsCancellationRequested AndAlso previewPreset IsNot Nothing Then
                        Dim result = previewCompile.GetAwaiter().GetResult()
                        If result.Success Then
                            If presetEffects.Count >= 16 Then presetEffects.Remove(presetEffects.Keys.First())
                            presetEffects(previewPreset.Id) = result.Bytecode
                            DisplayPreset(result.Bytecode)
                        Else
                            PresetPreviewFailed()
                        End If
                    End If
                Catch ex As Exception
                    PresetPreviewFailed()
                Finally
                    previewCancellation.Dispose()
                    previewCancellation = Nothing
                    previewCompile = Nothing
                End Try
            End If
            If Not presetBrowser.isVisible OrElse previewPreset Is Nothing Then Return
            If previewCompile Is Nothing AndAlso previewDue > 0 AndAlso now >= previewDue Then
                previewDue = 0
                Try
                    Dim cached As Byte() = Nothing
                    If presetEffects.TryGetValue(previewPreset.Id, cached) Then
                        DisplayPreset(cached)
                    Else
                        Dim source = ShaderGenerator.Generate(previewDocument)
                        previewCancellation = New CancellationTokenSource()
                        previewCompile = ShaderCompiler.CompileAsync(source, Backend, compiler,
                            Path.Combine(staging, "Gallery"), previewCancellation.Token)
                    End If
                Catch ex As Exception
                    PresetPreviewFailed()
                End Try
            End If
            If presetClock.IsRunning AndAlso now >= nextPresetFrame Then
                nextPresetFrame = now + Stopwatch.Frequency \ 24
                DrawPresetFrame()
            End If
        End Sub

        Private Sub PresetPreviewFailed()
            If previewPreset Is Nothing Then Return
            Find(Of TextElement)("PresetStatus").Text = "Still preview · Animation unavailable"
            For Each key In {"PresetPlay", "PresetRestart"}
                Find(Of Button)(key).isEnabled = False
            Next
            RequestRender()
        End Sub

        Private Sub DisplayPreset(bytecode As Byte())
            Dim effect = XamlNativeEffect.FromCompiledShader(bytecode)
            effect.ShaderGraphJson = previewDocument.ToJson()
            If ShaderGenerator.UsesAudio(previewDocument) Then
                effect.AudioFrame = presetAudio
                effect.AudioSampler = Function(t) ShaderAudioFrame.CreateDemo(t).Values
            End If
            presetPreview.VisualEffect = effect
            presetPoster.isVisible = False
            presetPreview.isVisible = True
            Find(Of TextElement)("PresetStatus").Text = PresetCategoryName(previewPreset) &
                If(ShaderGenerator.UsesAudio(previewDocument), "  ·  Demo audio", "  ·  Default settings")
            If Find(Of Button)("PresetPlay").Text = "Pause" Then presetClock.Start()
            DrawPresetFrame()
        End Sub

        Private Sub DrawPresetFrame()
            Dim time = presetClock.Elapsed.TotalSeconds
            Dim effect = presetPreview.VisualEffect
            If effect IsNot Nothing Then
                effect.TimeOverride = CSng(time)
                effect.AudioFrame?.FillDemo(time)
            End If
            Find(Of TextElement)("PresetClock").Text = time.ToString("0.00", CultureInfo.InvariantCulture) & " s"
            RequestRender()
        End Sub

        Private Sub PlayPreset()
            If previewPreset Is Nothing Then Return
            Dim button = Find(Of Button)("PresetPlay")
            If Not button.isEnabled Then Return
            If button.Text = "Pause" Then
                presetClock.Stop()
                button.Text = "Play"
            Else
                If presetPreview.VisualEffect IsNot Nothing Then presetClock.Start()
                button.Text = "Pause"
            End If
            RequestRender()
        End Sub

        Private Sub RestartPreset()
            presetClock.Reset()
            If presetPreview.VisualEffect IsNot Nothing Then presetClock.Start()
            Find(Of Button)("PresetPlay").Text = "Pause"
            DrawPresetFrame()
        End Sub
    End Class
End Namespace

Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.ShaderEditor
Imports ProjectZ.Shared.Drawing.UI
Imports ProjectZ.Shared.Drawing.UI.Advanced
Imports ProjectZ.Shared.Drawing.UI.Input
Imports ProjectZ.Shared.Drawing.UI.Layout
Imports ProjectZ.Shared.Drawing.UI.Primitives
Imports ProjectZ.Windows.Composition

Namespace Windows.ShaderEditing
    Partial Friend NotInheritable Class ShaderEditorScene
        Private presetBrowser As CanvasPanel
        Private presetSearch As Textbox
        Private presetCategory As ComboBox
        Private presetResults As ListBox
        Private presetCatalog As IReadOnlyList(Of ShaderPreset)
        Private presetMatches As ShaderPreset() = Array.Empty(Of ShaderPreset)()
        Private presetAtlas As Texture2D
        Private presetTileIndices As Dictionary(Of ShaderPreset, Integer)

        Private Sub SetUpPresetBrowser()
            presetBrowser = Find(Of CanvasPanel)("PresetBrowser")
            presetSearch = Find(Of Textbox)("PresetSearch")
            presetCategory = Find(Of ComboBox)("PresetCategory")
            presetResults = Find(Of ListBox)("PresetResults")
            If hosted Then
                presetCatalog = If(surface, SurfaceMaterials.Presets, ShaderPresets.All)
            Else
                presetCatalog = ShaderPresets.All.Concat(SurfaceMaterials.Presets).ToArray()
            End If
            presetCategory.Items = New List(Of String) From {"All categories"}
            presetCategory.Items.AddRange(presetCatalog.Select(AddressOf PresetCategoryName).Distinct(StringComparer.Ordinal))
            presetCategory.SelectedIndex = 0
            presetCategory.ItemAppearance = Sub(index, row, label) label.ForegroundColor = theme.TextColor
            presetResults.VirtualizeItemTemplates = False
            presetResults.ItemVisualFactory = AddressOf CreatePresetRow
            AddHandler presetSearch.OnTextChanged, Sub(args) FilterPresets()
            AddHandler presetSearch.Submitted, AddressOf LoadSelectedPreset
            AddHandler presetCategory.SelectionChanged, Sub(sender, index) FilterPresets()
            AddHandler presetResults.SelectionChanged, Sub(sender, index) DescribePreset()
            Bind("Presets", Sub() ShowPresetBrowser(True))
            Bind("ClosePresets", Sub() ShowPresetBrowser(False))
            Bind("UsePreset", AddressOf LoadSelectedPreset)
        End Sub

        Private Sub ArrangePresetBrowser(width As Integer, height As Integer)
            root.SetChildPosition(presetBrowser, New Vector2((width - presetBrowser.Size.X) / 2, (height - presetBrowser.Size.Y) / 2))
        End Sub

        Private Sub StylePresetBrowser(settings As WindowAppearanceSettings)
            presetCategory.BackgroundColor = settings.BackgroundColor
            presetCategory.DropDownBackgroundColor = settings.SurfaceColor
            presetCategory.DropDownHighlightColor = Color.Lerp(settings.SurfaceColor, settings.AccentColor, 0.3F)
            presetCategory.DropDownIndicatorColor = settings.AccentColor
            presetResults.BackgroundColor = settings.BackgroundColor
            presetResults.SelectionColor = presetCategory.DropDownHighlightColor
            presetResults.BorderColor = Color.Lerp(settings.SurfaceColor, settings.TextColor, 0.16F)
            Find(Of TextElement)("PresetTitle").ForegroundColor = settings.AccentColor
            Find(Of TextElement)("PresetSearchHint").ForegroundColor = Color.Lerp(settings.TextColor, settings.SurfaceColor, 0.34F)
            RestylePresetCategories(settings)
        End Sub

        Private Sub RestylePresetCategories(settings As WindowAppearanceSettings)
            For Each row In presetResults.Children.OfType(Of RectangleElement)()
                For Each item In row.Children.OfType(Of CanvasPanel)()
                    For Each label In item.Children.OfType(Of TextElement)().Skip(1)
                        label.ForegroundColor = PresetLabelColor(settings, True)
                    Next
                Next
            Next
        End Sub

        Private Shared Function PresetLabelColor(settings As WindowAppearanceSettings, category As Boolean) As Color
            Return If(category, Color.Lerp(settings.TextColor, settings.SurfaceColor, 0.32F), settings.TextColor)
        End Function

        Private Function CreatePresetRow(index As Integer) As SceneElement
            Dim preset = presetMatches(index)
            Dim bounds = ShaderPresetThumbnails.TileBounds(presetTileIndices(preset))
            Dim tile As New ImageElement(Me) With {
                .Texture = presetAtlas, .SourceRectangle = bounds, .Stretch = ImageStretch.Fill,
                .Size = New Vector2(bounds.Width, bounds.Height), .isMouseBypassEnabled = True}
            Dim row As New CanvasPanel(Me) With {.Size = New Vector2(presetResults.Size.X, presetResults.ItemHeight), .isMouseBypassEnabled = True}
            Dim title = PresetLabel(preset.Name, False)
            Dim category = PresetLabel(PresetCategoryName(preset), True)
            row.Children.Add(tile)
            row.Children.Add(title)
            row.Children.Add(category)
            row.SetChildPosition(tile, New Vector2(10, 8))
            row.SetChildPosition(title, New Vector2(72, 11))
            row.SetChildPosition(category, New Vector2(72, 34))
            Return row
        End Function

        Private Function PresetLabel(text As String, category As Boolean) As TextElement
            Return New TextElement(Me) With {
                .Text = text, .ForegroundColor = PresetLabelColor(theme, category),
                .FontScale = If(category, 0.71F, 0.9F), .TextWrapping = TextWrapping.NoWrap,
                .UseXamlTextLayout = True, .isMouseBypassEnabled = True}
        End Function

        Private Sub EnsurePresetAtlas()
            If presetAtlas IsNot Nothing Then Return
            presetTileIndices = New Dictionary(Of ShaderPreset, Integer)()
            For index = 0 To presetCatalog.Count - 1
                presetTileIndices.Add(presetCatalog(index), index)
            Next
            Dim size = ShaderPresetThumbnails.AtlasSize(presetCatalog.Count)
            Dim texture As New Texture2D(graphicsDevice, size.X, size.Y)
            Try
                texture.SetData(ShaderPresetThumbnails.CreateAtlas(presetCatalog))
                presetAtlas = texture
            Catch
                texture.Dispose()
                Throw
            End Try
        End Sub

        Private Sub ShowPresetBrowser(visible As Boolean)
            If visible Then ClearEditorFocus() Else FocusElement(Nothing)
            If Not visible Then presetCategory.IsDropDownOpen = False
            presetBrowser.isVisible = visible
            RefreshModalState()
            If visible Then
                EnsurePresetAtlas()
                FilterPresets()
                FocusElement(presetSearch)
            End If
            RequestRender()
        End Sub

        Private Sub FilterPresets()
            If Not presetBrowser.isVisible Then Return
            Dim category = If(presetCategory.SelectedIndex > 0, presetCategory.SelectedItem, Nothing)
            Dim query = presetSearch.Text.Trim()
            Find(Of TextElement)("PresetSearchHint").isVisible = query.Length = 0
            presetMatches = presetCatalog.Where(Function(preset) (category Is Nothing OrElse PresetCategoryName(preset) = category) AndAlso
                (preset.Name.Contains(query, StringComparison.OrdinalIgnoreCase) OrElse
                 PresetCategoryName(preset).Contains(query, StringComparison.OrdinalIgnoreCase) OrElse
                 preset.Description.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray()
            presetResults.Items = presetMatches.Select(Function(preset) preset.Name).ToList()
            presetResults.SelectedIndex = If(presetMatches.Length > 0, 0, -1)
            If presetMatches.Length > 0 Then presetResults.ScrollIntoView(0)
            Find(Of TextElement)("PresetCount").Text = presetMatches.Length & " of " & presetCatalog.Count & " presets"
            DescribePreset()
        End Sub

        Private Function PresetCategoryName(preset As ShaderPreset) As String
            Return If(Not hosted AndAlso SurfaceMaterials.Presets.Contains(preset), "Material / " & preset.Category, preset.Category)
        End Function

        Private Sub DescribePreset()
            Dim selected = presetMatches.ElementAtOrDefault(presetResults.SelectedIndex)
            Find(Of TextElement)("PresetDescription").Text = If(selected?.Description, "No matching presets.")
            Find(Of Button)("UsePreset").isEnabled = selected IsNot Nothing
            RequestRender()
        End Sub

        Private Sub LoadSelectedPreset()
            Dim selected = presetMatches.ElementAtOrDefault(presetResults.SelectedIndex)
            If selected Is Nothing Then Return
            ShowPresetBrowser(False)
            Confirm(Sub()
                        SetDocument(selected.CreateDocument.Invoke(), Nothing, keepSaved:=hosted)
                        SetStatus("Loaded " & selected.Name & If(hosted, " · Apply to update the clip", ""))
                        ' Preview a new preset without sending it to the host.
                        pendingRunPublishes = False
                        pendingRun = 1
                    End Sub)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then presetAtlas?.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class
End Namespace

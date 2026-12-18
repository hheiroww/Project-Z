Imports System.Diagnostics
Imports System.IO
Imports System.Text.Json
Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports Microsoft.Xna.Framework.Input
Imports ProjectZ.ShaderEditor
Imports ProjectZ.Shared.Drawing.UI
Imports ProjectZ.Shared.Drawing.UI.Advanced
Imports ProjectZ.Shared.Drawing.UI.Input
Imports ProjectZ.Shared.Drawing.UI.Layout
Imports ProjectZ.Shared.Drawing.UI.Primitives
Imports ProjectZ.Windows.Composition
Imports Forms = System.Windows.Forms

Namespace Windows.ShaderEditing
    Partial Friend NotInheritable Class ShaderEditorScene
        Private presetBrowser, presetGallery, presetDetail, presetViewport As CanvasPanel
        Private presetSearch As Textbox
        Private presetCategory, presetInput As ComboBox
        Private presetResults As ListBox
        Private presetCatalog As ShaderPreset()
        Private presetMatches As ShaderPreset() = Array.Empty(Of ShaderPreset)()
        Private presetAtlas As Texture2D
        Private presetTileIndices As Dictionary(Of ShaderPreset, Integer)
        Private presetColumns As Integer
        Private presetFilter As String = "All"
        Private presetExpanded As Boolean
        Private previousWindowState As Forms.FormWindowState
        Private ReadOnly preferences As EditorPreferences = EditorPreferences.Read()

        Private NotInheritable Class EditorPreferences
            Public Property LiveApply As Boolean = True
            Public Property Favorites As New HashSet(Of String)
            Public Property Recent As New List(Of String)

            Private Shared Function SettingsPath() As String
                Dim folder = Environment.GetEnvironmentVariable("PROJECTZ_SHADER_EDITOR_SETTINGS")
                If String.IsNullOrWhiteSpace(folder) Then
                    folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectZ", "ShaderEditor")
                End If
                Return Path.Combine(folder, "Preferences.json")
            End Function

            Public Shared Function Read() As EditorPreferences
                Try
                    Dim value = JsonSerializer.Deserialize(Of EditorPreferences)(File.ReadAllText(SettingsPath()))
                    If value?.Favorites IsNot Nothing AndAlso value.Recent IsNot Nothing Then Return value
                Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    ' A missing or corrupt local preference file must not block the editor.
                End Try
                Return New EditorPreferences()
            End Function

            Public Sub Save()
                Try
                    Dim fileName = SettingsPath()
                    Directory.CreateDirectory(Path.GetDirectoryName(fileName))
                    File.WriteAllText(fileName, JsonSerializer.Serialize(Me))
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    ' Continue to use these settings for the lifetime of this editor.
                End Try
            End Sub
        End Class

        Private Sub SetUpPresetBrowser()
            presetBrowser = Find(Of CanvasPanel)("PresetBrowser")
            presetGallery = Find(Of CanvasPanel)("PresetGallery")
            presetDetail = Find(Of CanvasPanel)("PresetDetail")
            presetViewport = Find(Of CanvasPanel)("PresetViewport")
            presetPreview = Find(Of ImageElement)("PresetPreview")
            presetPoster = Find(Of ImageElement)("PresetPoster")
            presetSearch = Find(Of Textbox)("PresetSearch")
            presetCategory = Find(Of ComboBox)("PresetCategory")
            presetInput = Find(Of ComboBox)("PresetInput")
            presetResults = Find(Of ListBox)("PresetResults")
            Dim all = ShaderPresets.All.Concat(SurfaceMaterials.Presets).ToArray()
            ' Atlas offsets always refer to the complete catalog, including in a material-only host.
            presetTileIndices = all.Select(Function(item, index) (item, index)).ToDictionary(Function(entry) entry.item, Function(entry) entry.index)
            presetCatalog = all.Where(Function(item) Not hosted OrElse SurfaceMaterials.Presets.Contains(item) = surface).
                OrderByDescending(Function(item) item.Id = "nebula-simulator").
                ThenByDescending(Function(item) ShaderPresets.IsGenerator(item)).ToArray()
            presetCategory.Items = New List(Of String) From {"All categories"}
            presetCategory.Items.AddRange(presetCatalog.Select(AddressOf PresetCategoryName).Distinct(StringComparer.Ordinal))
            presetInput.Items = New List(Of String) From {"Sample image", "Transparent"}
            For Each combo In {presetCategory, presetInput}
                combo.SelectedIndex = 0
                combo.ItemAppearance = Sub(index, row, label) label.ForegroundColor = theme.TextColor
            Next
            presetResults.WrapItems = True
            presetResults.ItemVisualFactory = AddressOf CreatePresetCard
            AddHandler presetSearch.OnTextChanged, Sub(args) FilterPresets()
            AddHandler presetCategory.SelectionChanged, Sub(sender, index) FilterPresets()
            AddHandler presetResults.SelectionChanged, Sub(sender, index) DescribePreset()
            AddHandler presetInput.SelectionChanged, Sub(sender, index) UpdatePresetInput()
            For Each filterName In {"All", "New", "Favorites", "Recent"}
                Dim key = filterName
                Bind("Filter" & key, Sub()
                                         presetFilter = key
                                         FilterPresets()
                                     End Sub)
            Next
            Find(Of Button)("FilterNew").isVisible = Not surface
            Bind("Presets", Sub() ShowPresetBrowser(True))
            Bind("ClosePresets", Sub() ShowPresetBrowser(False))
            Bind("UsePreset", AddressOf LoadSelectedPreset)
            Bind("PresetFavorite", AddressOf ToggleFavorite)
            Bind("PresetPlay", AddressOf PlayPreset)
            Bind("PresetRestart", AddressOf RestartPreset)
            Bind("PresetFull", AddressOf ToggleExpandedPreview)
            Bind("PresetCustom", AddressOf PickPresetInput)
        End Sub

        Private Sub ArrangePresetBrowser(width As Integer, height As Integer)
            ' Keep controls below the native title-bar hit region, even at 1010 x 560.
            Dim w = width, h = height - 43
            root.SetChildPosition(presetBrowser, New Vector2(0, 43))
            presetBrowser.Size = New Vector2(w, h)
            Dim detailWidth = If(presetExpanded, w, Math.Clamp(CInt(w * 0.39), 386, 630))
            Dim galleryWidth = w - detailWidth
            presetGallery.isVisible = Not presetExpanded
            If Not presetExpanded Then
                presetGallery.Size = New Vector2(galleryWidth, h)
                presetSearch.Size = New Vector2(galleryWidth - 252, 32)
                presetGallery.SetChildPosition(presetCategory, New Vector2(galleryWidth - 226, 49))
                presetGallery.SetChildPosition(Find(Of TextElement)("PresetCount"), New Vector2(16, h - 28))
                presetGallery.SetChildPosition(Find(Of TextElement)("PresetHint"), New Vector2(187, h - 28))
                Dim available = galleryWidth - 32
                presetColumns = Math.Max(3, available \ 180)
                Dim cardWidth = available \ presetColumns
                Dim cardHeight = CInt((cardWidth - 14) * 9 / 16) + 57
                Dim changed = presetResults.ItemWidth <> cardWidth OrElse presetResults.ItemHeight <> cardHeight
                presetResults.Size = New Vector2(available, h - 135)
                presetResults.ItemWidth = cardWidth
                If changed Then
                    presetResults.ItemHeight = cardHeight
                    BindPresetCards()
                    If presetMatches.Length > 0 AndAlso presetResults.SelectedIndex >= 0 Then presetResults.ScrollIntoView(presetResults.SelectedIndex)
                End If
            End If
            presetBrowser.SetChildPosition(presetDetail, New Vector2(galleryWidth, 0))
            presetDetail.Size = New Vector2(detailWidth, h)
            Dim viewHeight = Math.Min(CInt((detailWidth - 32) * 9 / 16), h - If(presetExpanded, 130, 297))
            Dim viewWidth = CInt(viewHeight * 16 / 9)
            Dim viewTop = If(presetExpanded, (h - viewHeight - 34) \ 2, 49)
            presetDetail.SetChildPosition(presetViewport, New Vector2((detailWidth - viewWidth) \ 2, viewTop))
            presetViewport.Size = New Vector2(viewWidth, viewHeight)
            For Each child In presetViewport.Children
                child.Size = presetViewport.Size
            Next
            Find(Of TextElement)("PresetName").Size = New Vector2(detailWidth - 78, 25)
            presetDetail.SetChildPosition(Find(Of Button)("ClosePresets"), New Vector2(detailWidth - 52, 9))
            Dim controls = viewTop + viewHeight + 9
            For Each entry In {("PresetPlay", 16), ("PresetRestart", 98), ("PresetFull", detailWidth - 134)}
                presetDetail.SetChildPosition(Find(Of Button)(entry.Item1), New Vector2(entry.Item2, controls))
            Next
            presetDetail.SetChildPosition(Find(Of TextElement)("PresetClock"), New Vector2(184, controls + 7))
            For Each entry In {("PresetStatus", controls + 40), ("PresetDescription", controls + 64)}
                Dim label = Find(Of TextElement)(entry.Item1)
                label.MaxWidth = detailWidth - 32
                label.Size = New Vector2(detailWidth - 32, label.Size.Y)
                presetDetail.SetChildPosition(label, New Vector2(16, entry.Item2))
            Next
            presetDetail.SetChildPosition(presetInput, New Vector2(16, controls + 128))
            presetDetail.SetChildPosition(Find(Of Button)("PresetCustom"), New Vector2(204, controls + 128))
            presetDetail.SetChildPosition(Find(Of Button)("UsePreset"), New Vector2(detailWidth - 156, h - 49))
            presetDetail.SetChildPosition(Find(Of Button)("PresetFavorite"), New Vector2(16, h - 49))
            For Each key In {"PresetDescription", "PresetInput", "PresetCustom", "UsePreset", "PresetFavorite"}
                Find(Of SceneElement)(key).isVisible = Not presetExpanded
            Next
            Find(Of Button)("PresetFull").Text = If(presetExpanded, "Exit full screen", "Full screen")
            RequestRender()
        End Sub

        Private Sub ToggleExpandedPreview()
            Dim form = DirectCast(owner, Forms.Form)
            If Not presetExpanded Then previousWindowState = form.WindowState
            presetExpanded = Not presetExpanded
            form.WindowState = If(presetExpanded, Forms.FormWindowState.Maximized, previousWindowState)
            ArrangePresetBrowser(CInt(root.Size.X), CInt(root.Size.Y))
        End Sub

        Private Sub StylePresetBrowser(settings As WindowAppearanceSettings)
            For Each combo In {presetCategory, presetInput}
                combo.BackgroundColor = settings.BackgroundColor
                combo.DropDownBackgroundColor = settings.SurfaceColor
                combo.DropDownHighlightColor = Color.Lerp(settings.SurfaceColor, settings.AccentColor, 0.3F)
                combo.DropDownIndicatorColor = settings.AccentColor
            Next
            presetDetail.BackgroundColor = settings.BackgroundColor
            presetResults.BackgroundColor = settings.BackgroundColor
            presetResults.SelectionColor = Color.Lerp(settings.SurfaceColor, settings.AccentColor, 0.5F)
            presetResults.BorderColor = Color.Lerp(settings.SurfaceColor, settings.TextColor, 0.16F)
            Find(Of TextElement)("PresetTitle").ForegroundColor = settings.AccentColor
            Find(Of TextElement)("PresetStatus").ForegroundColor = Color.Lerp(settings.AccentColor, Color.White, 0.35F)
            For Each key In {"PresetHint", "PresetCount", "PresetSearchHint"}
                Find(Of TextElement)(key).ForegroundColor = Color.Lerp(settings.TextColor, settings.SurfaceColor, 0.25F)
            Next
            StyleFilters()
        End Sub

        Private Sub StyleFilters()
            For Each key In {"All", "New", "Favorites", "Recent"}
                Find(Of Button)("Filter" & key).BackgroundColor = If(presetFilter = key, presetResults.SelectionColor, theme.SurfaceColor)
            Next
        End Sub

        Private Function CreatePresetCard(index As Integer) As SceneElement
            Dim preset = presetMatches(index)
            Dim width = presetResults.ItemWidth, height = presetResults.ItemHeight
            Dim card As New CanvasPanel(Me) With {.Size = New Vector2(width, height), .isMouseBypassEnabled = True, .Clip = True}
            Dim tile As New ImageElement(Me) With {
                .Texture = presetAtlas, .SourceRectangle = ShaderPresetThumbnails.TileBounds(presetTileIndices(preset)),
                .Stretch = ImageStretch.Fill, .Size = New Vector2(width - 14, height - 57), .isMouseBypassEnabled = True}
            Dim title = PresetLabel(preset.Name, theme.TextColor, 0.87F, width)
            Dim favorite = preferences.Favorites.Contains(preset.Id)
            Dim audio = ShaderPresets.IsGenerator(preset)
            Dim caption = PresetCategoryName(preset) & If(audio AndAlso preset.Category = "Generators", "  ·  Audio", "") & If(favorite, "  ·  ★", "")
            Dim category = PresetLabel(caption, If(audio, New Color(112, 218, 224), New Color(160, 182, 213)), 0.73F, width)
            card.Children.Add(tile)
            card.Children.Add(title)
            card.Children.Add(category)
            card.SetChildPosition(tile, New Vector2(7, 7))
            card.SetChildPosition(title, New Vector2(8, height - 46))
            card.SetChildPosition(category, New Vector2(8, height - 24))
            Return card
        End Function

        Private Function PresetLabel(text As String, ink As Color, scale As Single, width As Single) As TextElement
            Return New TextElement(Me) With {
                .Text = text, .ForegroundColor = ink, .Size = New Vector2(width - 12, 22),
                .FontScale = scale, .TextWrapping = TextWrapping.NoWrap,
                .UseXamlTextLayout = True, .isMouseBypassEnabled = True}
        End Function

        Private Sub ShowPresetBrowser(visible As Boolean)
            If visible Then ClearEditorFocus() Else FocusElement(Nothing)
            If Not visible Then
                presetCategory.IsDropDownOpen = False
                presetInput.IsDropDownOpen = False
                If presetExpanded Then ToggleExpandedPreview()
                StopPresetPreview()
            End If
            presetBrowser.isVisible = visible
            RefreshModalState()
            If visible Then
                If presetAtlas Is Nothing Then presetAtlas = ShaderPresetThumbnails.LoadAtlas(graphicsDevice)
                If presetPreview.Texture Is Nothing Then InitializePresetInput()
                FilterPresets()
                FocusElement(presetSearch)
            End If
            RequestRender()
        End Sub

        Private Function SelectedPreset() As ShaderPreset
            Return presetMatches.ElementAtOrDefault(presetResults.SelectedIndex)
        End Function

        Private Sub FilterPresets()
            If Not presetBrowser.isVisible Then Return
            Dim previous = SelectedPreset()
            Dim category = If(presetCategory.SelectedIndex > 0, presetCategory.SelectedItem, Nothing)
            Dim query = presetSearch.Text.Trim()
            Find(Of TextElement)("PresetSearchHint").isVisible = query.Length = 0
            Dim results = presetCatalog.Where(Function(item) (category Is Nothing OrElse PresetCategoryName(item) = category) AndAlso
                (item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) OrElse
                 PresetCategoryName(item).Contains(query, StringComparison.OrdinalIgnoreCase) OrElse
                 item.Description.Contains(query, StringComparison.OrdinalIgnoreCase)))
            Select Case presetFilter
                Case "Favorites" : results = results.Where(Function(item) preferences.Favorites.Contains(item.Id))
                Case "New" : results = results.Where(AddressOf ShaderPresets.IsGenerator)
                Case "Recent" : results = results.Where(Function(item) preferences.Recent.Contains(item.Id)).
                    OrderBy(Function(item) preferences.Recent.IndexOf(item.Id))
            End Select
            presetMatches = results.ToArray()
            presetResults.Items = presetMatches.Select(Function(item) item.Name).ToList()
            BindPresetCards()
            presetResults.SelectedIndex = If(presetMatches.Length > 0, Math.Max(0, Array.IndexOf(presetMatches, previous)), -1)
            If presetMatches.Length > 0 Then presetResults.ScrollIntoView(presetResults.SelectedIndex)
            Find(Of TextElement)("PresetCount").Text = presetMatches.Length & " of " & presetCatalog.Length & " presets"
            StyleFilters()
        End Sub

        Private Sub BindPresetCards()
            For Each row In presetResults.Children.OfType(Of RectangleElement)()
                AddHandler row.MouseLeftDoubleClick, Sub(point) LoadSelectedPreset()
            Next
        End Sub

        Private Function PresetCategoryName(preset As ShaderPreset) As String
            Return If(Not hosted AndAlso SurfaceMaterials.Presets.Contains(preset), "Material / " & preset.Category, preset.Category)
        End Function

        Private Sub DescribePreset()
            Dim selected = SelectedPreset()
            Find(Of TextElement)("PresetName").Text = If(selected?.Name, "No matching presets")
            Find(Of TextElement)("PresetDescription").Text = If(selected?.Description, "Choose All, clear your search or select a different category.")
            Find(Of Button)("PresetFavorite").Text = If(selected IsNot Nothing AndAlso preferences.Favorites.Contains(selected.Id), "Remove favorite", "Add favorite")
            For Each key In {"UsePreset", "PresetFavorite", "PresetPlay", "PresetRestart", "PresetFull"}
                Find(Of Button)(key).isEnabled = selected IsNot Nothing
            Next
            QueuePresetPreview(selected)
            RequestRender()
        End Sub

        Private Sub ToggleFavorite()
            Dim selected = SelectedPreset()
            If selected Is Nothing Then Return
            If Not preferences.Favorites.Add(selected.Id) Then preferences.Favorites.Remove(selected.Id)
            preferences.Save()
            FilterPresets()
        End Sub

        Private Sub BrowseShortcut(key As Keys)
            If presetCategory.IsDropDownOpen OrElse presetInput.IsDropDownOpen Then Return
            Dim nextIndex = presetResults.SelectedIndex
            Select Case key
                Case Keys.Escape
                    If presetExpanded Then ToggleExpandedPreview() Else ShowPresetBrowser(False)
                    Return
                Case Keys.Enter : LoadSelectedPreset() : Return
                Case Keys.F11 : If nextIndex >= 0 Then ToggleExpandedPreview()
                    Return
                Case Keys.Up : nextIndex -= presetColumns
                Case Keys.Down : nextIndex += presetColumns
                Case Keys.Left, Keys.Right
                    If FocusedElement Is presetSearch AndAlso presetSearch.Text.Length > 0 Then Return
                    nextIndex += If(key = Keys.Left, -1, 1)
                Case Keys.Space
                    If FocusedElement IsNot presetSearch Then PlayPreset()
                    Return
                Case Else : Return
            End Select
            If presetMatches.Length = 0 Then Return
            FocusElement(Nothing)
            presetResults.SelectedIndex = Math.Clamp(nextIndex, 0, presetMatches.Length - 1)
            presetResults.ScrollIntoView(presetResults.SelectedIndex)
        End Sub

        Private Sub LoadSelectedPreset()
            Dim selected = SelectedPreset()
            If selected Is Nothing OrElse Not presetBrowser.isVisible Then Return
            ShowPresetBrowser(False)
            Confirm(Sub()
                        preferences.Recent.Remove(selected.Id)
                        preferences.Recent.Insert(0, selected.Id)
                        If preferences.Recent.Count > 16 Then preferences.Recent.RemoveRange(16, preferences.Recent.Count - 16)
                        preferences.Save()
                        SetDocument(selected.CreateDocument.Invoke(), Nothing, keepSaved:=hosted)
                        SetStatus("Loaded " & selected.Name & If(hosted AndAlso Not preferences.LiveApply, " · Apply to update the clip", ""))
                        QueueAutoRun(forcePreview:=True)
                        If ShaderPresets.IsGenerator(selected) AndAlso Not playback.IsRunning Then TogglePlayback()
                    End Sub)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                StopPresetPreview()
                presetAtlas?.Dispose()
                presetSample?.Dispose()
                presetTransparent?.Dispose()
                presetCustomImage?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class
End Namespace

Imports System.Xml
Imports Microsoft.Xna.Framework
Imports ProjectZ.Shared.Drawing.UI
Imports ProjectZ.Shared.Drawing.UI.Input
Imports ProjectZ.Shared.Drawing.UI.Layout
Imports ProjectZ.Shared.Drawing.UI.Primitives
Imports ProjectZ.Shared.Drawing.UI.Advanced

Namespace [Shared].Drawing.Designer
    ' Opt-in WPF measure/arrange for linked windows. No app-specific coordinates.
    Friend NotInheritable Class LegacyWindowLayout
        Private ReadOnly scene As Scene
        Private ReadOnly nodes As Dictionary(Of SceneElement, XmlElement)
        Private ReadOnly customMeasures As New Dictionary(Of SceneElement, Func(Of Single, Vector2))
        Private ReadOnly runtimeElements As New HashSet(Of SceneElement)
        Private revision As Integer
        Public Sub New(scene As Scene, map As Dictionary(Of XmlElement, SceneElement))
            Me.scene = scene
            nodes = map.ToDictionary(Function(p) p.Value, Function(p) p.Key)
        End Sub
        Public Sub Invalidate()
            revision += 1
        End Sub

        Public Sub Attach()
            For Each pair In nodes
                Dim item = pair.Key, xml = pair.Value
                If xml.HasAttribute("Type", "urn:projectz:import") AndAlso item.ImportedMeasure IsNot Nothing Then
                    customMeasures.Add(item, item.ImportedMeasure)
                    Continue For
                End If
                item.ImportedMeasure = Function(width) Measure(item, width)
                AddHandler item.VisibilityChanged, Sub() revision += 1
                If TypeOf item Is ListBox Then
                    AddHandler DirectCast(item, ListBox).WrappedItemsExtentChanged, Sub() revision += 1
                End If
                item.Padding = ThicknessValue(xml.GetAttribute("Padding"))
                If TypeOf item Is TextElement Then
                    Dim text = DirectCast(item, TextElement)
                    text.isMouseBypassEnabled = True
                    If text.TextTrimming <> TextTrimming.None AndAlso Not xml.HasAttribute("TextWrapping") Then
                        text.TextWrapping = TextWrapping.NoWrap
                    End If
                    Dim size = Number(xml, "FontSize", 12)
                    text.FontScale = size * 0.75F / 12
                    AddHandler text.TextChanged, Sub() revision += 1
                End If
                If TypeOf item Is Button Then
                    Dim button = DirectCast(item, Button)
                    button.AutoSize = ButtonAutoSize.None
                End If
                If TypeOf item Is StackPanel Then DirectCast(item, StackPanel).AutoSize = False
                If TypeOf item Is WrapPanel Then
                    Dim wrap = DirectCast(item, WrapPanel)
                    wrap.HorizontalSpacing = 0 : wrap.VerticalSpacing = 0
                End If
                AttachArrangement(item, xml)
            Next
        End Sub

        Public Sub AddRuntimeElement(item As SceneElement, xml As XmlElement)
            nodes.Add(item, xml)
            runtimeElements.Add(item)
            item.ImportedMeasure = Function(width) Measure(item, width)
            AttachArrangement(item, xml)
            Invalidate()
        End Sub

        Public Sub RemoveRuntimeElement(item As SceneElement)
            If Not runtimeElements.Remove(item) Then Return
            nodes.Remove(item)
            item.ImportedMeasure = Nothing
            item.ImportedLayout = Nothing
            Invalidate()
        End Sub

        Private Sub AttachArrangement(item As SceneElement, xml As XmlElement)
            If Not ({"Window", "UserControl", "ContentControl", "Border", "Grid", "DockPanel", "StackPanel", "WrapPanel", "TabItem", "Menu"}.Contains(xml.LocalName) OrElse
                    (TypeOf item Is Button AndAlso ImportedButtonContent(item) IsNot Nothing)) Then Return

            Dim lastPosition As New Vector2(Single.NaN)
            Dim lastSize As New Vector2(Single.NaN)
            Dim lastRevision = -1
            item.ImportedLayout = Sub()
                                      If lastRevision = revision AndAlso lastPosition = item.Position AndAlso lastSize = item.Size Then Return
                                      If lastRevision = revision AndAlso lastSize = item.Size Then
                                          ' Translating the viewport preserves the measured child sizes.
                                          Dim delta = item.Position - lastPosition
                                          For Each child In VisualChildren(item)
                                              child.Position += delta
                                          Next
                                      Else
                                          Arrange(item)
                                      End If
                                      lastPosition = item.Position
                                      lastSize = item.Size
                                      lastRevision = revision
                                  End Sub
        End Sub

        Private Function VisualChildren(item As SceneElement) As SceneElement()
            Return item.Children.Where(Function(c) nodes.ContainsKey(c) AndAlso c.isVisible).ToArray()
        End Function

        Private Function ImportedButtonContent(item As SceneElement) As SceneElement
            Return item.Children.FirstOrDefault(Function(child) nodes.ContainsKey(child))
        End Function

        Public Function Measure(item As SceneElement, width As Single) As Vector2
            Dim xml = nodes(item)
            Dim available = Math.Max(1, width - item.Margin.Left - item.Margin.Right)
            available = Math.Min(available, Number(xml, "Width", available))
            Dim isRuntime = runtimeElements.Contains(item)
            available = Math.Min(available, If(isRuntime, item.MaxSize.X, Number(xml, "MaxWidth", Single.MaxValue)))
            Dim desired As Vector2
            Dim customMeasure As Func(Of Single, Vector2) = Nothing
            If customMeasures.TryGetValue(item, customMeasure) Then
                desired = customMeasure.Invoke(available)
            ElseIf TypeOf item Is TextElement Then
                Dim text = DirectCast(item, TextElement)
                desired = text.MeasureXamlText(available)
            ElseIf TypeOf item Is ImageElement Then
                Dim image = DirectCast(item, ImageElement)
                If image.Texture IsNot Nothing Then
                    Dim ratio = Math.Min(available / image.Texture.Width, Number(xml, "MaxHeight", image.Texture.Height) / image.Texture.Height)
                    desired = New Vector2(image.Texture.Width * ratio, image.Texture.Height * ratio)
                End If
            ElseIf TypeOf item Is Button Then
                Dim button = DirectCast(item, Button)
                Dim visual = ImportedButtonContent(item)
                If visual IsNot Nothing AndAlso visual.isVisible Then
                    Dim content = Measure(visual, available - item.Padding.Left - item.Padding.Right)
                    desired = ControlDesired(item, available, content.X, content.Y)
                Else
                    Dim textSize = scene.MeasureText(button.Font, button.Text)
                    desired = ControlDesired(item, available, textSize.X + 10, Math.Max(28, textSize.Y))
                End If
            ElseIf TypeOf item Is RadioButton Then
                Dim radio = DirectCast(item, RadioButton)
                Dim textSize = scene.MeasureText(radio.Font, radio.Content)
                desired = ControlDesired(item, available, radio.CircleSize + 8 + textSize.X, Math.Max(28, textSize.Y))
            ElseIf TypeOf item Is CheckBox Then
                Dim check = DirectCast(item, CheckBox)
                Dim content = check.MeasureContent()
                desired = ControlDesired(item, available, content.X, content.Y)
            ElseIf TypeOf item Is Separator Then
                desired = ControlDesired(item, available, 0, 1)
            ElseIf TypeOf item Is Trackbar OrElse TypeOf item Is ProgressBar Then
                desired = ControlDesired(item, available, 100, 28)
            ElseIf TypeOf item Is Textbox Then
                Dim input = DirectCast(item, Textbox)
                desired = ControlDesired(item, available, Math.Max(80, scene.MeasureText(input.Font, input.Text).X), 30)
            ElseIf TypeOf item Is ComboBox Then
                Dim label = item.Children.OfType(Of TextElement)().FirstOrDefault()
                Dim naturalWidth = If(label Is Nothing, 80, Math.Max(80, scene.MeasureText(label.Font, label.Text).X + 30))
                desired = ControlDesired(item, available, naturalWidth, 30)
            ElseIf TypeOf item Is ScrollViewer OrElse TypeOf item Is ListBox Then
                Dim natural As Vector2
                Dim viewer = TryCast(item, ScrollViewer)
                For Each child In VisualChildren(item)
                    Dim childSize = Measure(child, available)
                    natural.X = Math.Max(natural.X, childSize.X)
                    ' A bounded scroll host should reserve room for wrapped cards in an Auto row.
                    If viewer IsNot Nothing AndAlso child Is viewer.Content AndAlso TypeOf child Is ListBox AndAlso DirectCast(child, ListBox).WrapItems Then natural.Y = childSize.Y
                Next
                Dim list = TryCast(item, ListBox)
                If list IsNot Nothing AndAlso list.WrapItems Then
                    natural = list.MeasureWrappedItems(available - item.Padding.Left - item.Padding.Right)
                End If
                desired = New Vector2(If(IsUnconstrained(available), natural.X + item.Padding.Left + item.Padding.Right, available),
                                      natural.Y + item.Padding.Top + item.Padding.Bottom)
            ElseIf TypeOf item Is GroupBox Then
                Dim group = DirectCast(item, GroupBox)
                Dim contentSize As Vector2
                If group.Content IsNot Nothing AndAlso nodes.ContainsKey(group.Content) Then contentSize = Measure(group.Content, Math.Max(1, available - item.Padding.Left - item.Padding.Right - 8))
                desired = contentSize + New Vector2(8 + item.Padding.Left + item.Padding.Right, group.HeaderHeight + 4 + item.Padding.Top + item.Padding.Bottom)
            ElseIf TypeOf item Is TabControl Then
                Dim tabs = DirectCast(item, TabControl)
                Dim contentSize As Vector2
                If tabs.SelectedIndex >= 0 AndAlso tabs.SelectedIndex < tabs.Tabs.Count Then
                    Dim content = tabs.Tabs(tabs.SelectedIndex).Content
                    If content IsNot Nothing AndAlso nodes.ContainsKey(content) Then contentSize = Measure(content, available)
                End If
                desired = contentSize + New Vector2(0, tabs.TabHeaderHeight)
            ElseIf TypeOf item Is UniformGrid Then
                Dim uniform = DirectCast(item, UniformGrid)
                Dim children = VisualChildren(item)
                Dim columns = If(uniform.Columns > 0, uniform.Columns, If(uniform.Rows > 0, CInt(Math.Ceiling(children.Length / CDbl(uniform.Rows))), CInt(Math.Ceiling(Math.Sqrt(children.Length)))))
                columns = Math.Max(1, columns)
                Dim rows = If(uniform.Rows > 0, uniform.Rows, CInt(Math.Ceiling(children.Length / CDbl(columns))))
                Dim cellSize As Vector2
                Dim childWidth = If(IsUnconstrained(available), Single.MaxValue, Math.Max(1, available - item.Padding.Left - item.Padding.Right) / columns)
                For Each child In children
                    cellSize = Vector2.Max(cellSize, Measure(child, childWidth))
                Next
                desired = New Vector2(cellSize.X * columns + item.Padding.Left + item.Padding.Right, cellSize.Y * rows + item.Padding.Top + item.Padding.Bottom)
            ElseIf TypeOf item Is WrapPanel Then
                Dim wrap = DirectCast(item, WrapPanel)
                desired = LayoutWrap(wrap, available, Number(xml, "Height", Single.MaxValue), False)
            ElseIf TypeOf item Is Grid Then
                Dim innerWidth = Math.Max(1, available - item.Padding.Left - item.Padding.Right)
                If IsUnconstrained(innerWidth) Then innerWidth = TrackSizes(item, True, innerWidth, 0, False).Sum()
                Dim rows = TrackSizes(item, False, innerWidth, 0, False)
                desired = New Vector2(innerWidth + item.Padding.Left + item.Padding.Right, rows.Sum() + item.Padding.Top + item.Padding.Bottom)
            Else
                Dim horizontalStack = TypeOf item Is StackPanel AndAlso DirectCast(item, StackPanel).Orientation = Orientation.Horizontal
                For Each child In VisualChildren(item)
                    Dim childSize = Measure(child, If(horizontalStack, Single.MaxValue, available - item.Padding.Left - item.Padding.Right))
                    If horizontalStack Then
                        desired.X += childSize.X
                        desired.Y = Math.Max(desired.Y, childSize.Y)
                    ElseIf TypeOf item Is StackPanel Then
                        desired.X = Math.Max(desired.X, childSize.X)
                        desired.Y += childSize.Y
                    Else
                        desired.X = Math.Max(desired.X, childSize.X)
                        desired.Y = Math.Max(desired.Y, childSize.Y)
                    End If
                Next
                desired += New Vector2(item.Padding.Left + item.Padding.Right, item.Padding.Top + item.Padding.Bottom)
            End If
            desired.X = Number(xml, "Width", desired.X)
            desired.Y = Number(xml, "Height", desired.Y)
            Dim minimum = If(isRuntime, item.MinSize, New Vector2(Number(xml, "MinWidth", 0), Number(xml, "MinHeight", 0)))
            Dim maximum = If(isRuntime, item.MaxSize, New Vector2(Number(xml, "MaxWidth", Single.MaxValue), Number(xml, "MaxHeight", Single.MaxValue)))
            desired = Vector2.Min(Vector2.Max(desired, minimum), maximum)
            Return desired + New Vector2(item.Margin.Left + item.Margin.Right, item.Margin.Top + item.Margin.Bottom)
        End Function

        Private Shared Function IsUnconstrained(width As Single) As Boolean
            Return Single.IsPositiveInfinity(width) OrElse width = Single.MaxValue
        End Function

        Private Shared Function ControlDesired(item As SceneElement, available As Single, naturalWidth As Single, naturalHeight As Single) As Vector2
            ' A docked or aligned control asks for its intrinsic size. The arrange
            ' pass still fills the available slot when the control stretches.
            Return New Vector2(Math.Min(available, naturalWidth + item.Padding.Left + item.Padding.Right),
                               naturalHeight + item.Padding.Top + item.Padding.Bottom)
        End Function

        Private Function TrackSizes(item As SceneElement, horizontal As Boolean, width As Single, height As Single,
                                    stretch As Boolean, Optional columns As Single() = Nothing) As Single()
            Dim grid = DirectCast(item, Grid)
            Dim definitions = If(horizontal, grid.ColumnDefinitions, grid.RowDefinitions)
            If definitions.Count = 0 Then definitions = New List(Of GridDefinition) From {GridDefinition.StarSize()}
            Dim desired(definitions.Count - 1) As Single
            Dim modes(definitions.Count - 1) As GridSizeMode
            Dim needsMeasure As Boolean
            For track = 0 To definitions.Count - 1
                Dim definition = definitions(track)
                modes(track) = definition.SizeMode.GetValueOrDefault(If(definition.Size < 0, GridSizeMode.Auto,
                    If(definition.Size = 0, GridSizeMode.Star, GridSizeMode.Pixel)))
                needsMeasure = needsMeasure OrElse modes(track) = GridSizeMode.Auto OrElse
                    (modes(track) = GridSizeMode.Star AndAlso Not stretch)
            Next
            If Not needsMeasure Then Return Grid.ComputeTrackSizes(definitions, If(horizontal, width, height), desired, stretch)
            If Not horizontal AndAlso columns Is Nothing Then
                columns = TrackSizes(item, True, width, height, Not IsUnconstrained(width))
            End If
            Dim trackProperty = If(horizontal, "Grid.Column", "Grid.Row")
            Dim spanProperty = If(horizontal, "Grid.ColumnSpan", "Grid.RowSpan")
            For Each child In VisualChildren(item)
                Dim xml = nodes(child)
                Dim index = Math.Clamp(CInt(Number(xml, trackProperty, 0)), 0, definitions.Count - 1)
                Dim span = Math.Clamp(CInt(Number(xml, spanProperty, 1)), 1, definitions.Count - index)
                ' Spanning content can use the star track's remaining space;
                ' it must not force that entire width into an adjacent Auto track.
                Dim flexible = 0
                Dim established = 0.0
                For track = index To index + span - 1
                    Dim mode = modes(track)
                    If span > 1 AndAlso stretch AndAlso mode = GridSizeMode.Star Then
                        flexible = 0
                        Exit For
                    End If
                    established += If(mode = GridSizeMode.Pixel, definitions(track).Size, desired(track))
                    If mode = GridSizeMode.Auto OrElse (mode = GridSizeMode.Star AndAlso Not stretch) Then flexible += 1
                Next
                If flexible = 0 Then Continue For
                Dim childWidth = Single.MaxValue
                If Not horizontal Then
                    Dim col = Math.Clamp(CInt(Number(xml, "Grid.Column", 0)), 0, columns.Length - 1)
                    childWidth = TrackExtent(columns, col, CInt(Number(xml, "Grid.ColumnSpan", 1)))
                End If
                Dim size = Measure(child, childWidth)
                Dim requested = If(horizontal, size.X, size.Y)
                Dim addition = Math.Max(0, requested - CSng(established)) / flexible
                For track = index To index + span - 1
                    If modes(track) = GridSizeMode.Auto OrElse (modes(track) = GridSizeMode.Star AndAlso Not stretch) Then
                        desired(track) += addition
                    End If
                Next
            Next
            Return Grid.ComputeTrackSizes(definitions, If(horizontal, width, height), desired, stretch)
        End Function

        Private Shared Function TrackExtent(sizes As Single(), start As Integer, count As Integer) As Single
            If count <= 0 Then Return 0
            Dim length = 0.0
            For track = start To start + Math.Min(count, sizes.Length - start) - 1
                length += sizes(track)
            Next
            Return CSng(length)
        End Function

        Private Sub Arrange(item As SceneElement)
            If TypeOf item Is WrapPanel Then
                LayoutWrap(DirectCast(item, WrapPanel), item.Size.X, item.Size.Y, True)
                Return
            End If
            If TypeOf item Is DockPanel Then
                ArrangeDock(DirectCast(item, DockPanel))
                Return
            End If
            Dim width = Math.Max(1, item.Size.X - item.Padding.Left - item.Padding.Right)
            Dim height = Math.Max(0, item.Size.Y - item.Padding.Top - item.Padding.Bottom)
            Dim start = item.Position + New Vector2(item.Padding.Left, item.Padding.Top)
            Dim stackOffset As Single
            Dim stack = TryCast(item, StackPanel)
            Dim horizontalStack = stack IsNot Nothing AndAlso stack.Orientation = Orientation.Horizontal
            Dim children = VisualChildren(item)
            Dim trimWidth = width
            If horizontalStack AndAlso children.Any(AddressOf CanTrimText) Then
                ' Keep ordinary siblings at their intrinsic widths. Only labels
                ' that request trimming share the available space.
                For Each child In children
                    If Not CanTrimText(child) Then trimWidth -= Measure(child, Single.MaxValue).X
                Next
                trimWidth = Math.Max(0, trimWidth)
            End If
            Dim isGrid = TypeOf item Is Grid
            Dim columns = If(isGrid, TrackSizes(item, True, width, height, True), {width})
            Dim rows = If(isGrid, TrackSizes(item, False, width, height, True,
                                             If(IsUnconstrained(width), Nothing, columns)), {height})
            For Each child In children
                Dim xml = nodes(child)
                Dim col = Math.Clamp(CInt(Number(xml, "Grid.Column", 0)), 0, columns.Length - 1)
                Dim row = Math.Clamp(CInt(Number(xml, "Grid.Row", 0)), 0, rows.Length - 1)
                Dim slotWidth = TrackExtent(columns, col, CInt(Number(xml, "Grid.ColumnSpan", 1)))
                Dim slotHeight = TrackExtent(rows, row, CInt(Number(xml, "Grid.RowSpan", 1)))
                Dim trimText = horizontalStack AndAlso CanTrimText(child)
                Dim ha = xml.GetAttribute("HorizontalAlignment"), va = xml.GetAttribute("VerticalAlignment")
                Dim fixedWidth = Single.IsFinite(Number(xml, "Width", Single.NaN))
                Dim fixedHeight = Single.IsFinite(Number(xml, "Height", Single.NaN))
                Dim stretchHorizontally = ha = "" OrElse ha = "Stretch"
                Dim stretchVertically = va = "" OrElse va = "Stretch"
                ' Stretch slots already have their size from the track calculation.
                ' Measure here only when positioning or sizing uses the natural extent.
                Dim desired = Vector2.Zero
                If stack IsNot Nothing OrElse fixedWidth OrElse fixedHeight OrElse Not stretchHorizontally OrElse
                    Not stretchVertically OrElse customMeasures.ContainsKey(child) Then
                    desired = Measure(child, If(horizontalStack, Single.MaxValue, slotWidth))
                End If
                If trimText Then
                    Dim minimum = Number(xml, "MinWidth", 0) + child.Margin.Left + child.Margin.Right
                    desired.X = Math.Max(minimum, Math.Min(desired.X, trimWidth))
                    trimWidth = Math.Max(0, trimWidth - desired.X)
                End If
                Dim location = start + New Vector2(TrackExtent(columns, 0, col), TrackExtent(rows, 0, row))
                If stack IsNot Nothing Then
                    If horizontalStack Then
                        location.X += stackOffset
                        slotWidth = desired.X
                        stackOffset += slotWidth
                    Else
                        location.Y += stackOffset
                        slotHeight = desired.Y
                        stackOffset += slotHeight
                    End If
                End If
                Dim margin = child.Margin
                Dim childWidth = Math.Max(0, slotWidth - margin.Left - margin.Right)
                Dim childHeight = Math.Max(0, slotHeight - margin.Top - margin.Bottom)
                If fixedWidth OrElse Not stretchHorizontally Then childWidth = Math.Max(0, desired.X - margin.Left - margin.Right)
                If fixedHeight OrElse Not stretchVertically Then childHeight = Math.Max(0, desired.Y - margin.Top - margin.Bottom)
                If isGrid AndAlso CanTrimText(child) Then
                    childWidth = Math.Min(childWidth, Math.Max(0, slotWidth - margin.Left - margin.Right))
                End If
                If ha = "Center" Then
                    location.X += (slotWidth - margin.Left - margin.Right - childWidth) / 2
                ElseIf fixedWidth AndAlso stretchHorizontally Then
                    location.X += Math.Max(0, slotWidth - margin.Left - margin.Right - childWidth) / 2
                End If
                If va = "Center" Then
                    location.Y += (slotHeight - margin.Top - margin.Bottom - childHeight) / 2
                ElseIf fixedHeight AndAlso stretchVertically Then
                    location.Y += Math.Max(0, slotHeight - margin.Top - margin.Bottom - childHeight) / 2
                End If
                location += New Vector2(margin.Left, margin.Top)
                If ha = "Right" Then location.X += slotWidth - margin.Left - margin.Right - childWidth
                If va = "Bottom" Then location.Y += slotHeight - margin.Top - margin.Bottom - childHeight
                If child.Position <> location Then child.Position = location
                Dim finalSize As New Vector2(childWidth, childHeight)
                If child.Size <> finalSize Then child.Size = finalSize
            Next
        End Sub

        Private Function CanTrimText(item As SceneElement) As Boolean
            Dim text = TryCast(item, TextElement)
            Return text IsNot Nothing AndAlso text.TextWrapping = TextWrapping.NoWrap AndAlso
                text.TextTrimming <> TextTrimming.None AndAlso Not Single.IsFinite(Number(nodes(item), "Width", Single.NaN))
        End Function

        Private Sub ArrangeDock(panel As DockPanel)
            Dim left = panel.Position.X + panel.Padding.Left, top = panel.Position.Y + panel.Padding.Top
            Dim right = panel.Position.X + panel.Size.X - panel.Padding.Right, bottom = panel.Position.Y + panel.Size.Y - panel.Padding.Bottom
            Dim children = panel.Children.Where(Function(child) nodes.ContainsKey(child) AndAlso nodes(child).GetAttribute("Visibility") <> "Collapsed").ToArray()
            For index = 0 To children.Length - 1
                Dim child = children(index), xml = nodes(child)
                Dim desired = Measure(child, Math.Max(0, right - left))
                Dim x = left, y = top, width = Math.Max(0, right - left), height = Math.Max(0, bottom - top)
                If Not panel.LastChildFill OrElse index <> children.Length - 1 Then
                    Select Case xml.GetAttribute("DockPanel.Dock")
                        Case "Top" : height = Math.Min(height, desired.Y) : top += height
                        Case "Bottom" : height = Math.Min(height, desired.Y) : bottom -= height : y = bottom
                        Case "Right" : width = Math.Min(width, desired.X) : right -= width : x = right
                        Case Else : width = Math.Min(width, desired.X) : left += width
                    End Select
                End If
                Dim margin = child.Margin
                Dim horizontalAlignment = xml.GetAttribute("HorizontalAlignment"), verticalAlignment = xml.GetAttribute("VerticalAlignment")
                Dim childWidth = Math.Max(0, width - margin.Left - margin.Right), childHeight = Math.Max(0, height - margin.Top - margin.Bottom)
                If xml.HasAttribute("Width") OrElse (horizontalAlignment <> "" AndAlso horizontalAlignment <> "Stretch") Then
                    childWidth = Math.Min(childWidth, Math.Max(0, desired.X - margin.Left - margin.Right))
                End If
                If xml.HasAttribute("Height") OrElse (verticalAlignment <> "" AndAlso verticalAlignment <> "Stretch") Then
                    childHeight = Math.Min(childHeight, Math.Max(0, desired.Y - margin.Top - margin.Bottom))
                End If
                x += margin.Left : y += margin.Top
                If horizontalAlignment = "Center" Then x += (width - margin.Left - margin.Right - childWidth) / 2
                If horizontalAlignment = "Right" Then x += width - margin.Left - margin.Right - childWidth
                If verticalAlignment = "Center" Then y += (height - margin.Top - margin.Bottom - childHeight) / 2
                If verticalAlignment = "Bottom" Then y += height - margin.Top - margin.Bottom - childHeight
                child.Position = New Vector2(x, y) : child.Size = New Vector2(childWidth, childHeight)
            Next
        End Sub

        Private Function LayoutWrap(panel As WrapPanel, width As Single, height As Single, arrange As Boolean) As Vector2
            Dim horizontal = panel.Orientation = Orientation.Horizontal
            Dim available = Math.Max(1, If(horizontal, width - panel.Padding.Left - panel.Padding.Right, height - panel.Padding.Top - panel.Padding.Bottom))
            Dim cursor As Single, crossOffset As Single, lineExtent As Single, maximumExtent As Single
            For Each child In VisualChildren(panel)
                Dim size = Measure(child, Single.MaxValue)
                If panel.ItemWidth > 0 Then size.X = panel.ItemWidth
                If panel.ItemHeight > 0 Then size.Y = panel.ItemHeight
                Dim extent = If(horizontal, size.X, size.Y), cross = If(horizontal, size.Y, size.X)
                If cursor > 0 AndAlso cursor + extent > available Then
                    maximumExtent = Math.Max(maximumExtent, cursor)
                    crossOffset += lineExtent
                    cursor = 0 : lineExtent = 0
                End If
                If arrange Then
                    Dim margin = child.Margin
                    child.Position = panel.Position + New Vector2(panel.Padding.Left + margin.Left + If(horizontal, cursor, crossOffset), panel.Padding.Top + margin.Top + If(horizontal, crossOffset, cursor))
                    child.Size = New Vector2(Math.Max(0, size.X - margin.Left - margin.Right), Math.Max(0, size.Y - margin.Top - margin.Bottom))
                End If
                cursor += extent
                lineExtent = Math.Max(lineExtent, cross)
            Next
            maximumExtent = Math.Max(maximumExtent, cursor)
            Dim result = If(horizontal, New Vector2(maximumExtent, crossOffset + lineExtent), New Vector2(crossOffset + lineExtent, maximumExtent))
            Return result + New Vector2(panel.Padding.Left + panel.Padding.Right, panel.Padding.Top + panel.Padding.Bottom)
        End Function

        Private Shared Function Number(xml As XmlElement, name As String, fallback As Single) As Single
            Dim value As Single
            Return If(Single.TryParse(xml.GetAttribute(name), Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, value), value, fallback)
        End Function

        Private Shared Function ThicknessValue(value As String) As Thickness
            Dim parts = value.Split(","c)
            Dim values As New List(Of Integer)
            For Each part In parts
                Dim result As Integer
                Integer.TryParse(part, result)
                values.Add(result)
            Next
            If values.Count = 4 Then Return New Thickness(values(0), values(1), values(2), values(3))
            If values.Count = 2 Then Return New Thickness(values(0), values(1), values(0), values(1))
            Return New Thickness(values(0))
        End Function
    End Class
End Namespace

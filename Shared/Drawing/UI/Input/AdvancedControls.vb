Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.Shared.Drawing.UI.Primitives
Imports ProjectZ.Shared.Drawing.UI.Layout
Imports ProjectZ.Shared.Drawing.UI.Advanced
Imports System.Collections.Generic
Imports Microsoft.Xna.Framework.Input

Namespace [Shared].Drawing.UI.Input

    ''' <summary>
    ''' A ComboBox control that displays a dropdown list of items.
    ''' </summary>
    Public Class ComboBox
        Inherits RectangleElement

        Private _items As New List(Of String)
        Private _selectedIndex As Integer = -1
        Private _isDropDownOpen As Boolean = False
        Private _dropDownItems As New List(Of RectangleElement)
        Private _headerText As TextElement
        Private _dropDownButton As PolygonElement
        Private _itemHeight As Single = 28.0F
        Private Shadows ReadOnly ownerScene As Scene
        Private _highlightedIndex As Integer = -1
        Private _dropDownScroll As ScrollViewer
        Private _dropDownContent As DropDownPanel
        Private ReadOnly _dropDownLabels As New List(Of TextElement)
        Private ReadOnly _dropDownValues As New List(Of String)
        Private ReadOnly _rowFills As New List(Of Color)
        Private ReadOnly _rowBorders As New List(Of Color)
        Private ReadOnly _rowBorderWidths As New List(Of Single)
        Private _paintedHighlight As Integer = -1
        Private _dropDownGeometryDirty As Boolean = True
        Private _dropDownAppearanceDirty As Boolean = True
        Private _dropDownBounds As Rectangle
        Private _dropDownViewport As Vector2
        Private _dropDownBackgroundBlur As Single?
        Private _maxDropDownHeight As Single = 320.0F

        ' The owner lays out fixed-height rows only after geometry changes.
        ' Scrolling still invokes StackPanel's RectangleChanged arrangement;
        ' drawing the already arranged panel must not repeat that full walk.
        Private NotInheritable Class DropDownPanel
            Inherits StackPanel

            Public Sub New(scene As Scene)
                MyBase.New(scene)
            End Sub

            Protected Overrides Sub AlignChildren()
            End Sub
        End Class

        ''' <summary>Popup-only blur radius. Nothing inherits BackgroundBlur; an explicit zero disables popup blur.</summary>
        Public Property DropDownBackgroundBlur As Single?
            Get
                Return _dropDownBackgroundBlur
            End Get
            Set(value As Single?)
                If value.HasValue AndAlso (Not Single.IsFinite(value.Value) OrElse value.Value < 0 OrElse value.Value > 100) Then Throw New ArgumentOutOfRangeException(NameOf(value))
                If Nullable.Equals(_dropDownBackgroundBlur, value) Then Return
                _dropDownBackgroundBlur = value
                Scene?.RequestRender()
            End Set
        End Property

        ''' <summary>Maximum popup height in layout pixels. The viewport can constrain it further.</summary>
        Public Property MaxDropDownHeight As Single
            Get
                Return _maxDropDownHeight
            End Get
            Set(value As Single)
                If Not Single.IsFinite(value) OrElse value <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                If _maxDropDownHeight = value Then Return
                _maxDropDownHeight = value
                _dropDownGeometryDirty = True
                OnUserInvalidated()
            End Set
        End Property
        Public ReadOnly Property DropDownScrollViewer As ScrollViewer
            Get
                Return _dropDownScroll
            End Get
        End Property

        Public ReadOnly Property HighlightedIndex As Integer
            Get
                Return _highlightedIndex
            End Get
        End Property
        Public ReadOnly Property DropDownElements As IReadOnlyList(Of RectangleElement)
            Get
                Return _dropDownItems.AsReadOnly()
            End Get
        End Property
        Private _dropDownBackgroundColor As New Color(16, 35, 30, 242)
        Private _dropDownHighlightColor As New Color(36, 84, 68, 246)
        Private _dropDownIndicatorColor As New Color(122, 210, 184)
        Public Property DropDownBackgroundColor As Color
            Get
                Return _dropDownBackgroundColor
            End Get
            Set(value As Color)
                If _dropDownBackgroundColor = value Then Return
                _dropDownBackgroundColor = value
                _dropDownAppearanceDirty = True
                Scene?.RequestRender()
            End Set
        End Property
        Public Property DropDownHighlightColor As Color
            Get
                Return _dropDownHighlightColor
            End Get
            Set(value As Color)
                If _dropDownHighlightColor = value Then Return
                _dropDownHighlightColor = value
                _dropDownAppearanceDirty = True
                Scene?.RequestRender()
            End Set
        End Property
        Public Property DropDownIndicatorColor As Color
            Get
                Return _dropDownIndicatorColor
            End Get
            Set(value As Color)
                If _dropDownIndicatorColor = value Then Return
                _dropDownIndicatorColor = value
                _dropDownAppearanceDirty = True
                Scene?.RequestRender()
            End Set
        End Property

        Public Property DismissDistance As Single = 28.0F
        Private _itemIsEnabled As Func(Of Integer, Boolean)
        Private _itemAppearance As Action(Of Integer, RectangleElement, TextElement)
        Public Property ItemIsEnabled As Func(Of Integer, Boolean)
            Get
                Return _itemIsEnabled
            End Get
            Set(value As Func(Of Integer, Boolean))
                _itemIsEnabled = value
                _dropDownAppearanceDirty = True
                Scene?.RequestRender()
            End Set
        End Property
        Public Property ItemAppearance As Action(Of Integer, RectangleElement, TextElement)
            Get
                Return _itemAppearance
            End Get
            Set(value As Action(Of Integer, RectangleElement, TextElement))
                If _itemAppearance Is value Then Return
                _itemAppearance = value
                _dropDownAppearanceDirty = True
                ' A different customization delegate can change any row/text
                ' property. Recreate only for that explicit template change so
                ' styles removed by the new delegate cannot leak from the old one.
                If _dropDownScroll IsNot Nothing Then
                    DisposeDropDown()
                    If _isDropDownOpen Then UpdateDropDown()
                End If
                Scene?.RequestRender()
            End Set
        End Property

        Private editor As Textbox
        Public Event TextChanged()
        Private _isEditable As Boolean
        Public Property IsEditable As Boolean
            Get
                Return _isEditable
            End Get
            Set(value As Boolean)
                _isEditable = value
                editor.isVisible = value
                _headerText.isVisible = Not value
                AlignHeader()
            End Set
        End Property
        Public Property EditableText As String
            Get
                Return editor.Text
            End Get
            Set(value As String)
                editor.Text = value
            End Set
        End Property

        Public Event SelectionChanged(sender As ComboBox, selectedIndex As Integer)

        Public Property Items As List(Of String)
            Get
                Return _items
            End Get
            Set(value As List(Of String))
                If value Is Nothing Then Throw New ArgumentNullException(NameOf(value))
                _items = value
                If _selectedIndex >= _items.Count Then _selectedIndex = -1
                UpdateVisual()
            End Set
        End Property

        Public Property SelectedIndex As Integer
            Get
                Return _selectedIndex
            End Get
            Set(value As Integer)
                If value >= -1 AndAlso value < _items.Count Then
                    _selectedIndex = value
                    UpdateVisual()
                    RaiseEvent SelectionChanged(Me, _selectedIndex)
                End If
            End Set
        End Property

        Public ReadOnly Property SelectedItem As String
            Get
                If _selectedIndex >= 0 AndAlso _selectedIndex < _items.Count Then
                    Return _items(_selectedIndex)
                End If
                Return Nothing
            End Get
        End Property

        Public Property IsDropDownOpen As Boolean
            Get
                Return _isDropDownOpen
            End Get
            Set(value As Boolean)
                If _isDropDownOpen = value Then Return
                _isDropDownOpen = value
                If value Then
                    Dim ancestor = Parent
                    While ancestor IsNot Nothing
                        Dim scroll = TryCast(ancestor, ScrollViewer)
                        If scroll IsNot Nothing Then scroll.StopScrolling()
                        ancestor = ancestor.Parent
                    End While
                    _highlightedIndex = If(IsItemEnabled(_selectedIndex), _selectedIndex, FindEnabled(-1, 1))
                    Scene?.FocusElement(Me)
                End If
                UpdateDropDown()
                OnUserInvalidated()
            End Set
        End Property

        Public Property ItemHeight As Single
            Get
                Return _itemHeight
            End Get
            Set(value As Single)
                If Not Single.IsFinite(value) OrElse value <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                If _itemHeight = value Then Return
                _itemHeight = value
                _dropDownGeometryDirty = True
                UpdateVisual()
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            ownerScene = scene
            CanSelect = True
            BackgroundColor = New Color(45, 45, 45)
            Size = New Vector2(180, 32)

            _headerText = New TextElement(scene) With {
                .Text = "",
                .ForegroundColor = Color.White,
                .isMouseBypassEnabled = True
            }
            Children.Add(_headerText)

            _dropDownButton = New PolygonElement(scene, {New Vector2(0, 0), New Vector2(5, 5), New Vector2(10, 0), New Vector2(10, 3), New Vector2(5, 8), New Vector2(0, 3)}) With {
                .Size = New Vector2(10, 8), .FillColor = New Color(210, 232, 224),
                .isMouseBypassEnabled = True
            }
            Children.Add(_dropDownButton)
            editor = New Textbox(scene) With {.isVisible = False, .BackgroundColor = Color.Transparent, .ForegroundColor = Color.White}
            Children.Add(editor)
            AddHandler editor.OnTextChanged, Sub() RaiseEvent TextChanged()
            AddHandler MouseLeftClick, Sub(point) IsDropDownOpen = Not IsDropDownOpen
            AddHandler Deselected, Sub() IsDropDownOpen = False
            AddHandler VisibilityChanged, Sub()
                                              If Not isVisible Then IsDropDownOpen = False
                                          End Sub
            If ownerScene IsNot Nothing Then
                AddHandler ownerScene.OnMouseMove, AddressOf HandleSceneMouseMove
                AddHandler ownerScene.OnMouseLeftDown, AddressOf HandleSceneMouseLeftDown
                AddHandler ownerScene.OnPointerCancelled, AddressOf HandlePointerCancelled
            End If
        End Sub

        Private Function ContainsDropDownWithMargin(point As Point, margin As Single) As Boolean
            Dim bounds = Rectangle
            If _dropDownScroll IsNot Nothing Then bounds = Microsoft.Xna.Framework.Rectangle.Union(bounds, _dropDownScroll.Rectangle)
            bounds.Inflate(CInt(margin), CInt(margin))
            Return bounds.Contains(point)
        End Function

        Private Sub HandleSceneMouseMove(currentPoint As Point, lastPoint As Point)
            Dim captured = ownerScene?.CapturedPointerElement
            While captured IsNot Nothing
                If captured Is _dropDownScroll Then Return
                captured = captured.Parent
            End While
            If _isDropDownOpen AndAlso Not ContainsDropDownWithMargin(currentPoint, DismissDistance) Then
                IsDropDownOpen = False
            End If
        End Sub

        Private Sub HandleSceneMouseLeftDown(point As Point)
            If _isDropDownOpen AndAlso Not ContainsDropDownWithMargin(point, 0) Then IsDropDownOpen = False
        End Sub

        Private Sub HandlePointerCancelled()
            If _isDropDownOpen Then IsDropDownOpen = False
        End Sub

        Private Sub UpdateVisual()
            If _selectedIndex >= 0 AndAlso _selectedIndex < _items.Count Then
                _headerText.Text = _items(_selectedIndex)
                If editor IsNot Nothing Then editor.Text = _items(_selectedIndex)
            Else
                _headerText.Text = ""
            End If

            AlignHeader()
            If _isDropDownOpen Then UpdateDropDown()
        End Sub

        Private Sub AlignHeader()
            If editor IsNot Nothing Then
                editor.Position = Position + New Vector2(4, 2)
                editor.Size = New Vector2(Math.Max(0, Size.X - 30), Math.Max(0, Size.Y - 4))
            End If
            _headerText.Position = New Vector2(Position.X + 8, Position.Y + (Size.Y - _headerText.Size.Y) / 2)
            _dropDownButton.Position = New Vector2(Position.X + Size.X - 24, Position.Y + (Size.Y - _dropDownButton.Size.Y) / 2)
            _dropDownButton.RenderRotationOrigin = New Vector2(0.5F)
            _dropDownButton.RenderRotation = If(_isDropDownOpen, 180, 0)
        End Sub

        Protected Overrides Sub AlignChildren()
            AlignHeader()
            LayoutDropDown()
        End Sub

        Private Sub LayoutDropDown()
            If Not _isDropDownOpen OrElse _dropDownScroll Is Nothing OrElse Scene Is Nothing Then Return
            _dropDownScroll.BackgroundBlur = DropDownBackgroundBlur.GetValueOrDefault(BackgroundBlur)
            ' Tint the popup once, including gaps and scrollbar space. Row text
            ' and highlights are painted afterwards, outside the backdrop effect.
            _dropDownScroll.BackgroundColor = DropDownBackgroundColor
            If _dropDownAppearanceDirty Then RefreshDropDownAppearance()
            Dim scale = Scene.Quality.RenderScale
            Dim width = Scene.graphicsDevice.Viewport.Width / scale.X
            Dim height = Scene.graphicsDevice.Viewport.Height / scale.Y
            Dim bounds = Rectangle
            Dim viewport As New Vector2(width, height)
            If Not _dropDownGeometryDirty AndAlso bounds = _dropDownBounds AndAlso viewport = _dropDownViewport Then Return
            _dropDownBounds = bounds
            _dropDownViewport = viewport
            _dropDownGeometryDirty = False
            Dim below = Math.Max(0, height - bounds.Bottom - 4)
            Dim above = Math.Max(0, bounds.Top - 4)
            Dim desired = Math.Min(Math.Max(_itemHeight, MaxDropDownHeight), _items.Count * _itemHeight)
            Dim openAbove = below < desired AndAlso above > below
            Dim popupHeight = Math.Min(desired, If(openAbove, above, below))
            Dim popupWidth = Math.Min(bounds.Width, Math.Max(0, width - 8))
            Dim rowWidth = Math.Max(0, popupWidth - If(_items.Count * _itemHeight > popupHeight, 12, 0))
            Using _dropDownContent.DeferArrangement()
                _dropDownScroll.Position = New Vector2(Math.Clamp(CSng(bounds.Left), 4, Math.Max(4, width - popupWidth - 4)), If(openAbove, bounds.Top - popupHeight, bounds.Bottom))
                _dropDownScroll.Size = New Vector2(popupWidth, popupHeight)
                _dropDownContent.Size = New Vector2(rowWidth, _items.Count * _itemHeight)
                For Each item In _dropDownItems
                    item.Size = New Vector2(rowWidth, _itemHeight)
                Next
                _dropDownScroll.ScrollTo(_dropDownScroll.ScrollOffset)
                _dropDownContent.ArrangeChildren()
            End Using
            EnsureHighlightVisible()
        End Sub

        Private Sub EnsureHighlightVisible()
            If _dropDownScroll Is Nothing OrElse _highlightedIndex < 0 Then Return
            Dim top = _highlightedIndex * _itemHeight
            Dim offset = _dropDownScroll.ScrollOffset.Y
            If top < offset Then offset = top
            If top + _itemHeight > offset + _dropDownScroll.Size.Y Then offset = top + _itemHeight - _dropDownScroll.Size.Y
            _dropDownScroll.ScrollTo(New Vector2(0, offset))
        End Sub

        Private Function IsItemEnabled(index As Integer) As Boolean
            Return index >= 0 AndAlso index < _items.Count AndAlso (ItemIsEnabled Is Nothing OrElse ItemIsEnabled(index))
        End Function
        Private Function FindEnabled(start As Integer, direction As Integer) As Integer
            Dim index = start + direction
            While index >= 0 AndAlso index < _items.Count
                If IsItemEnabled(index) Then Return index
                index += direction
            End While
            Return -1
        End Function
        Private Sub Highlight(index As Integer)
            If index <> -1 AndAlso Not IsItemEnabled(index) Then Return
            _highlightedIndex = index
            EnsureHighlightVisible()
            If _paintedHighlight = index Then Return
            PaintDropDownRow(_paintedHighlight, False)
            PaintDropDownRow(index, True)
            _paintedHighlight = index
            OnUserInvalidated()
        End Sub

        Private Sub PaintDropDownRow(index As Integer, highlighted As Boolean)
            If index < 0 OrElse index >= _dropDownItems.Count OrElse index >= _rowFills.Count Then Return
            Dim item = _dropDownItems(index)
            item.BackgroundColor = If(highlighted, DropDownHighlightColor, _rowFills(index))
            item.BorderColor = If(highlighted, DropDownIndicatorColor, _rowBorders(index))
            item.BorderThickness = If(highlighted, 1.0F, _rowBorderWidths(index))
        End Sub

        ''' <summary>Refreshes enabled states and custom row styles after their backing data changes.</summary>
        Public Sub RefreshDropDownAppearance()
            _dropDownAppearanceDirty = False
            _rowFills.Clear()
            _rowBorders.Clear()
            _rowBorderWidths.Clear()
            For index = 0 To _dropDownItems.Count - 1
                Dim item = _dropDownItems(index)
                item.isEnabled = IsItemEnabled(index)
                item.BackgroundColor = Color.Transparent
                item.BorderColor = New Color(122, 180, 161, 40)
                item.BorderThickness = 1
                _dropDownLabels(index).ForegroundColor = Color.White
                If ItemAppearance IsNot Nothing Then ItemAppearance.Invoke(index, item, _dropDownLabels(index))
                _rowFills.Add(item.BackgroundColor)
                _rowBorders.Add(item.BorderColor)
                _rowBorderWidths.Add(item.BorderThickness)
            Next
            If Not IsItemEnabled(_highlightedIndex) Then _highlightedIndex = FindEnabled(-1, 1)
            _paintedHighlight = -1
            Highlight(_highlightedIndex)
            Scene?.RequestRender()
        End Sub
        Private Sub CommitHighlight()
            If IsItemEnabled(_highlightedIndex) Then SelectedIndex = _highlightedIndex
            IsDropDownOpen = False
            Scene?.FocusElement(Me)
        End Sub
        Protected Friend Overrides Function HandleNavigationKey(key As Keys, state As KeyboardState, keyPress As Boolean) As Boolean
            If key = Keys.Tab Then
                If Not keyPress Then IsDropDownOpen = False
                Return False
            End If
            Select Case key
                Case Keys.Down, Keys.Up, Keys.Home, Keys.End, Keys.PageDown, Keys.PageUp
                    If Not keyPress Then Return True
                    Dim wasOpen = IsDropDownOpen
                    IsDropDownOpen = True
                    If key = Keys.Home OrElse key = Keys.End Then
                        Highlight(If(key = Keys.Home, FindEnabled(-1, 1), FindEnabled(_items.Count, -1)))
                    ElseIf wasOpen OrElse _selectedIndex >= 0 Then
                        Dim direction = If(key = Keys.Up OrElse key = Keys.PageUp, -1, 1)
                        Dim steps = If(key = Keys.PageUp OrElse key = Keys.PageDown, Math.Max(1, CInt(Math.Floor(If(_dropDownScroll?.Size.Y, MaxDropDownHeight) / _itemHeight))), 1)
                        For stepIndex = 1 To steps
                            Dim nextIndex = FindEnabled(_highlightedIndex, direction)
                            If nextIndex < 0 Then Exit For
                            Highlight(nextIndex)
                        Next
                    End If
                    Return True
                Case Keys.Enter, Keys.Space, Keys.F4
                    If keyPress Then Return True
                    If IsEditable AndAlso key = Keys.Space AndAlso Not IsDropDownOpen Then Return False
                    If IsDropDownOpen Then CommitHighlight() Else IsDropDownOpen = True
                    Return True
                Case Keys.Escape
                    If Not IsDropDownOpen Then Return False
                    If Not keyPress Then IsDropDownOpen = False
                    Return True
            End Select
            Return False
        End Function

        Private Sub UpdateDropDown()
            AlignHeader()
            If Not _isDropDownOpen Then
                If _dropDownScroll IsNot Nothing Then
                    _dropDownScroll.StopScrolling()
                    Dim captured = Scene?.CapturedPointerElement
                    Dim ancestor = captured
                    While ancestor IsNot Nothing
                        If ancestor Is _dropDownScroll Then
                            Scene.ReleasePointerCapture(captured)
                            Exit While
                        End If
                        ancestor = ancestor.Parent
                    End While
                    _dropDownScroll.isVisible = False
                    _dropDownScroll.isEnabled = False
                End If
                Return
            End If
            If Scene Is Nothing Then Return

            ' Items remains a mutable List for compatibility. Compare once when
            ' opening/updating, so direct same-count edits are also detected.
            Dim sameItems = _dropDownValues.Count = _items.Count
            If sameItems Then
                For index = 0 To _items.Count - 1
                    If Not String.Equals(_dropDownValues(index), _items(index), StringComparison.Ordinal) Then
                        sameItems = False
                        Exit For
                    End If
                Next
            End If
            If _dropDownScroll Is Nothing OrElse Not sameItems Then BuildDropDown()
            _dropDownScroll.isVisible = True
            _dropDownScroll.isEnabled = True
            RefreshDropDownAppearance()
            LayoutDropDown()
            EnsureHighlightVisible()
        End Sub

        Private Sub BuildDropDown()
            DisposeDropDown()
            _dropDownScroll = New ScrollViewer(Scene) With {.Padding = New Thickness(0), .IsOverlay = True, .KeyboardFocusTarget = Me,
                .BackgroundColor = DropDownBackgroundColor, .CornerRadius = 4,
                .HorizontalScrollBarVisibility = 0, .VerticalScrollBarVisibility = 1}
            For Each chrome In _dropDownScroll.Children
                chrome.KeyboardFocusTarget = Me
            Next
            _dropDownContent = New DropDownPanel(Scene) With {.Padding = New Thickness(0), .Spacing = 0, .KeyboardFocusTarget = Me}
            _dropDownContent.VirtualizationViewport = _dropDownScroll
            _dropDownScroll.Content = _dropDownContent
            Using _dropDownContent.DeferArrangement()
                For index = 0 To _items.Count - 1
                    Dim rowIndex = index
                    Dim item As New RectangleElement(Scene) With {
                        .Size = New Vector2(Rectangle.Width, _itemHeight), .BackgroundColor = Color.Transparent,
                        .CornerRadius = 4, .KeyboardFocusTarget = Me
                    }
                    Dim label As New TextElement(Scene) With {
                        .Text = _items(index), .ForegroundColor = Color.White,
                        .Margin = New Thickness(8, 4, 0, 0), .isMouseBypassEnabled = True
                    }
                    item.Children.Add(label)
                    _dropDownItems.Add(item)
                    _dropDownLabels.Add(label)
                    _dropDownValues.Add(_items(index))
                    _dropDownContent.Children.Add(item)
                    AddHandler item.MouseEnter, Sub() Highlight(rowIndex)
                    AddHandler item.MouseLeftClick, Sub(p)
                                                        If Not item.isEnabled OrElse Not IsItemEnabled(rowIndex) Then Return
                                                        _highlightedIndex = rowIndex
                                                        CommitHighlight()
                                                    End Sub
                Next
            End Using
            _dropDownGeometryDirty = True
            Scene.AddElement(_dropDownScroll)
        End Sub

        Private Sub DisposeDropDown()
            _dropDownScroll?.Dispose()
            _dropDownScroll = Nothing
            _dropDownContent = Nothing
            _dropDownItems.Clear()
            _dropDownLabels.Clear()
            _dropDownValues.Clear()
            _rowFills.Clear()
            _rowBorders.Clear()
            _rowBorderWidths.Clear()
            _paintedHighlight = -1
            _dropDownGeometryDirty = True
        End Sub

        Public Sub AddItem(item As String)
            _items.Add(item)
            UpdateVisual()
        End Sub

        Public Sub RemoveItem(item As String)
            _items.Remove(item)
            If _selectedIndex >= _items.Count Then
                _selectedIndex = _items.Count - 1
            End If
            UpdateVisual()
        End Sub

        Public Sub ClearItems()
            _items.Clear()
            _selectedIndex = -1
            UpdateVisual()
        End Sub

        Protected Friend Overrides Sub doDraw(gameTime As GameTime)
            MyBase.doDraw(gameTime)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                If ownerScene IsNot Nothing Then
                    RemoveHandler ownerScene.OnMouseMove, AddressOf HandleSceneMouseMove
                    RemoveHandler ownerScene.OnMouseLeftDown, AddressOf HandleSceneMouseLeftDown
                    RemoveHandler ownerScene.OnPointerCancelled, AddressOf HandlePointerCancelled
                End If
                _isDropDownOpen = False
                DisposeDropDown()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

    ''' <summary>
    ''' A ListBox control that displays a scrollable list of items.
    ''' </summary>
    Public Class ListBox
        Inherits RectangleElement

        ''' <summary>Optional native item visuals, used by imported live DataTemplates.</summary>
        Public Property ItemVisualFactory As Func(Of Integer, SceneElement)
        Public Property ReleaseItemVisual As Action(Of Integer, SceneElement)
        Public Property VirtualizeItemTemplates As Boolean = True
        Public Property ItemIsEnabled As Func(Of Integer, Boolean)
        Public Property ItemAppearance As Action(Of Integer, RectangleElement, TextElement)
        Private _headerVisual As SceneElement
        Public Property HeaderVisual As SceneElement
            Get
                Return _headerVisual
            End Get
            Set(value As SceneElement)
                If _headerVisual IsNot Nothing Then
                    Children.Remove(_headerVisual)
                    _headerVisual.Dispose()
                End If
                _headerVisual = value
                If value IsNot Nothing Then Children.Add(value)
                Invalidate()
            End Set
        End Property
        Public Property HeaderHeight As Single = 24.0F
        Public Property ItemsOrientation As Orientation = Orientation.Vertical
        Public Property WrapItems As Boolean
        Public Property ItemWidth As Single = 100.0F
        Public Property MeasureWrappedTemplateWidth As Boolean
        Public Property MeasureWrappedTemplateHeight As Boolean
        Private measuredWrappedSlots As WrappedSlot() = Array.Empty(Of WrappedSlot)()
        Friend Event WrappedItemsExtentChanged()
        Private Structure WrappedSlot
            Public Location As Vector2
            Public Size As Vector2
        End Structure
        Private ReadOnly Property HasMeasuredWrappedTemplates As Boolean
            Get
                Return WrapItems AndAlso ItemVisualFactory IsNot Nothing AndAlso (MeasureWrappedTemplateWidth OrElse MeasureWrappedTemplateHeight)
            End Get
        End Property
        Private ReadOnly Property HeaderOffset As Single
            Get
                Return If(_headerVisual Is Nothing, 0.0F, HeaderHeight)
            End Get
        End Property
        Private Function ItemLocation(index As Integer) As Vector2
            If WrapItems Then
                If HasMeasuredWrappedTemplates AndAlso index < measuredWrappedSlots.Length Then Return measuredWrappedSlots(index).Location
                Dim columns = WrappedColumns(Size.X)
                Return New Vector2((index Mod columns) * WrappedItemWidth(Size.X), (index \ columns) * _itemHeight)
            End If
            If ItemsOrientation = Orientation.Horizontal Then Return New Vector2(index * ItemWidth, 0)
            Dim top As Single
            For row = 0 To Math.Min(index, _itemElements.Count) - 1
                top += _itemElements(row).Size.Y
            Next
            Return New Vector2(0, top)
        End Function

        Private Function WrappedItemWidth(availableWidth As Single) As Single
            Return Math.Clamp(ItemWidth, 1.0F, Math.Max(1.0F, availableWidth))
        End Function

        Private Function WrappedColumns(availableWidth As Single) As Integer
            Return CInt(Math.Clamp(Math.Floor(availableWidth / WrappedItemWidth(availableWidth)), 1.0, CDbl(Math.Max(1, _items.Count))))
        End Function

        Friend Function MeasureWrappedItems(availableWidth As Single) As Vector2
            If _items.Count = 0 Then Return Vector2.Zero
            If HasMeasuredWrappedTemplates Then Return ComputeMeasuredWrap(availableWidth)
            Dim columns = WrappedColumns(availableWidth)
            Dim rows = ((_items.Count - 1) \ columns) + 1
            Return New Vector2(columns * WrappedItemWidth(availableWidth), rows * _itemHeight)
        End Function
        Private Function ComputeMeasuredWrap(availableWidth As Single, Optional slots As WrappedSlot() = Nothing) As Vector2
            Dim limit = Math.Max(1.0F, availableWidth)
            Dim defaultWidth = WrappedItemWidth(limit)
            Dim measureWidth = If(MeasureWrappedTemplateWidth, limit, defaultWidth)
            Dim left As Single, top As Single, rowHeight As Single, usedWidth As Single
            For index = 0 To _itemElements.Count - 1
                Dim view = _itemElements(index).Children.FirstOrDefault()
                Dim desired = If(view?.ImportedMeasure Is Nothing, New Vector2(defaultWidth, _itemHeight), view.ImportedMeasure.Invoke(measureWidth))
                Dim width = If(MeasureWrappedTemplateWidth AndAlso Single.IsFinite(desired.X), Math.Max(1.0F, desired.X), defaultWidth)
                Dim height = If(MeasureWrappedTemplateHeight AndAlso Single.IsFinite(desired.Y), Math.Max(1.0F, desired.Y), _itemHeight)
                If left > 0 AndAlso left + width > limit Then
                    top += rowHeight
                    left = 0
                    rowHeight = 0
                End If
                If slots IsNot Nothing Then slots(index) = New WrappedSlot With {.Location = New Vector2(left, top), .Size = New Vector2(width, height)}
                left += width
                usedWidth = Math.Max(usedWidth, left)
                rowHeight = Math.Max(rowHeight, height)
            Next
            Return New Vector2(usedWidth, top + rowHeight)
        End Function
        Private ReadOnly Property ContentHeight As Single
            Get
                If _items.Count = 0 Then Return 0
                If HasMeasuredWrappedTemplates Then Return _measuredContentHeight
                If WrapItems Then Return MeasureWrappedItems(Size.X).Y
                If ItemsOrientation = Orientation.Horizontal Then Return _itemHeight
                Return If(_measuredContentHeight > 0, _measuredContentHeight, _items.Count * Math.Max(_itemHeight, estimatedTemplateHeight))
            End Get
        End Property

        Private _items As New List(Of String)
        Private _selectedIndex As Integer = -1
        Private _itemElements As New List(Of RectangleElement)
        Private deferredItemLayout As Integer
        Private estimatedTemplateHeight As Single = 24
        Private templateFrame As Long = Long.MinValue
        Private templateMilliseconds As Double
        Private Const TemplateBudgetMilliseconds As Double = 3
        Private scrollingItemIntoView As Boolean
        Private ReadOnly Property HasVirtualTemplates As Boolean
            Get
                Return VirtualizeItemTemplates AndAlso ItemVisualFactory IsNot Nothing AndAlso _items.Count > 64 AndAlso Not WrapItems AndAlso ItemsOrientation = Orientation.Vertical
            End Get
        End Property
        Private ReadOnly selectedIndices As New HashSet(Of Integer)
        Private selectionAnchor As Integer = -1
        Private focusedIndex As Integer = -1
        Public Property IsSelectionEnabled As Boolean = True
        ''' <summary>0 = single, 1 = multiple, 2 = extended selection.</summary>
        Public Property SelectionMode As Integer
        Public ReadOnly Property SelectedIndexes As Integer()
            Get
                Return selectedIndices.OrderBy(Function(index) index).ToArray()
            End Get
        End Property

        Public Sub SetSelection(indexes As IEnumerable(Of Integer))
            Dim values = indexes.Distinct().ToArray()
            If values.Any(Function(index) index < 0 OrElse index >= _items.Count) Then Throw New ArgumentOutOfRangeException(NameOf(indexes))
            If SelectionMode = 0 AndAlso values.Length > 1 Then Throw New InvalidOperationException("Single selection permits one item.")
            selectionAnchor = values.DefaultIfEmpty(-1).First()
            If selectionAnchor >= 0 Then focusedIndex = selectionAnchor
            ApplySelection(values, selectionAnchor)
        End Sub

        Private Sub ApplySelection(values As IEnumerable(Of Integer), primary As Integer)
            If primary = _selectedIndex AndAlso selectedIndices.SetEquals(values) Then Return
            selectedIndices.Clear()
            selectedIndices.UnionWith(values)
            _selectedIndex = primary
            UpdateItemColors()
            RaiseEvent SelectionChanged(Me, _selectedIndex)
        End Sub

        Public Sub SelectIndex(index As Integer, control As Boolean, shift As Boolean)
            If Not IsSelectionEnabled OrElse index < 0 OrElse index >= _items.Count Then Return
            focusedIndex = index
            If SelectionMode = 2 AndAlso shift Then
                If selectionAnchor < 0 Then selectionAnchor = If(_selectedIndex >= 0, _selectedIndex, index)
                Dim range = Enumerable.Range(Math.Min(selectionAnchor, index), Math.Abs(selectionAnchor - index) + 1)
                Dim nextSelection = If(control, selectedIndices.Concat(range), range).Distinct().ToArray()
                Dim primary = If(nextSelection.Contains(_selectedIndex), _selectedIndex, nextSelection(0))
                ApplySelection(nextSelection, primary)
            ElseIf SelectionMode = 1 OrElse (SelectionMode = 2 AndAlso control) Then
                selectionAnchor = index
                Dim nextSelection = New HashSet(Of Integer)(selectedIndices)
                If Not nextSelection.Add(index) Then nextSelection.Remove(index)
                Dim primary = If(nextSelection.Contains(_selectedIndex), _selectedIndex, nextSelection.DefaultIfEmpty(-1).First())
                ApplySelection(nextSelection, primary)
            Else
                SelectedIndex = If(SelectionMode = 0 AndAlso control AndAlso _selectedIndex = index, -1, index)
            End If
        End Sub

        Public Sub SelectAll()
            If SelectionMode = 0 Then Throw New NotSupportedException("SelectAll requires multiple selection.")
            Dim indexes = Enumerable.Range(0, _items.Count)
            ApplySelection(indexes, If(_selectedIndex >= 0, _selectedIndex, If(_items.Count > 0, 0, -1)))
        End Sub

        Protected Friend Overrides Function HandleNavigationKey(key As Keys, state As KeyboardState, keyPress As Boolean) As Boolean
            If Not IsSelectionEnabled OrElse _items.Count = 0 Then Return False
            Dim control = state.IsKeyDown(Keys.LeftControl) OrElse state.IsKeyDown(Keys.RightControl)
            Dim shift = state.IsKeyDown(Keys.LeftShift) OrElse state.IsKeyDown(Keys.RightShift)
            Dim alt = state.IsKeyDown(Keys.LeftAlt) OrElse state.IsKeyDown(Keys.RightAlt)
            If alt Then Return False
            If (key = Keys.A OrElse key = Keys.OemQuestion OrElse key = Keys.Divide) AndAlso
                control AndAlso Not shift AndAlso Not state.IsKeyDown(Keys.LeftWindows) AndAlso
                Not state.IsKeyDown(Keys.RightWindows) AndAlso SelectionMode = 2 Then
                If Not keyPress Then SelectAll()
                Return True
            End If
            Dim start = If(focusedIndex >= 0, focusedIndex, _selectedIndex)
            If key = Keys.Space Then
                If Not keyPress Then SelectIndex(Math.Max(0, start), control, shift)
                Return True
            End If

            Dim index As Integer
            Dim horizontal = ItemsOrientation = Orientation.Horizontal AndAlso Not WrapItems
            Select Case key
                Case Keys.Home : index = 0
                Case Keys.End : index = _items.Count - 1
                Case Keys.Up, Keys.Left
                    If (key = Keys.Up AndAlso horizontal) OrElse (key = Keys.Left AndAlso Not (horizontal OrElse WrapItems)) Then Return False
                    index = Math.Max(0, start - 1)
                Case Keys.Down, Keys.Right
                    If (key = Keys.Down AndAlso horizontal) OrElse (key = Keys.Right AndAlso Not (horizontal OrElse WrapItems)) Then Return False
                    index = Math.Min(_items.Count - 1, start + 1)
                Case Else
                    Return False
            End Select
            If Not keyPress Then Return True
            If ItemIsEnabled IsNot Nothing AndAlso Not ItemIsEnabled(index) Then Return True
            focusedIndex = index
            If SelectionMode = 0 OrElse (SelectionMode = 2 AndAlso (shift OrElse Not control)) Then SelectIndex(index, control, shift)
            ScrollIntoView(index)
            Return True
        End Function

        Friend Shared Sub SelectRowFromPointer(source As SceneElement)
            Dim current = source
            While current IsNot Nothing
                If TypeOf current Is ItemSurface Then
                    Dim row = DirectCast(current, ItemSurface)
                    If row.List.IsSelectionEnabled Then
                        Dim list = row.List
                        If Not row.isEnabled Then Return
                        Dim state = list.Scene.InputKeyboardState
                        list.Scene.FocusElement(list)
                        list.SelectIndex(row.Index, state.IsKeyDown(Keys.LeftControl) OrElse state.IsKeyDown(Keys.RightControl),
                                         state.IsKeyDown(Keys.LeftShift) OrElse state.IsKeyDown(Keys.RightShift))
                        Return
                    End If
                ElseIf current.CanSelect OrElse TypeOf current Is CheckBox OrElse TypeOf current Is RadioButton OrElse current.IsOverlay Then
                    ' The template's own interactive control owns its click.
                    Return
                End If
                current = current.Parent
            End While
        End Sub

        Private NotInheritable Class ItemSurface
            Inherits RectangleElement
            Public Sub New(list As ListBox, index As Integer)
                MyBase.New(list.Scene, newSpritebatch:=False)
                Me.List = list
                Me.Index = index
            End Sub
            Public ReadOnly List As ListBox
            Public ReadOnly Index As Integer
        End Class
        Private _itemHeight As Single = 24.0F
        Private _scrollOffset As Single = 0
        Private _selectionColor As Color = New Color(60, 100, 60)
        Private _measuredContentHeight As Single
        Private ReadOnly _verticalTrack As RectangleElement
        Private ReadOnly _verticalThumb As RectangleElement
        Private _verticalDragOffset As Single
        Private _verticalScrollBarVisibility As Integer = 1
        Private Const VerticalScrollBarWidth As Single = 12

        ' Matches the ScrollViewer visibility values: Disabled, Auto, Hidden, Visible.
        Public Property VerticalScrollBarVisibility As Integer
            Get
                Return _verticalScrollBarVisibility
            End Get
            Set(value As Integer)
                If value < 0 OrElse value > 3 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                If value = _verticalScrollBarVisibility Then Return
                _verticalScrollBarVisibility = value
                Invalidate()
            End Set
        End Property

        Public Event SelectionChanged(sender As ListBox, selectedIndex As Integer)

        Public Property Items As List(Of String)
            Get
                Return _items
            End Get
            Set(value As List(Of String))
                _items = value
                RebuildItems()
            End Set
        End Property

        Public Property SelectedIndex As Integer
            Get
                Return _selectedIndex
            End Get
            Set(value As Integer)
                If value >= -1 AndAlso value < _items.Count Then
                    SetSelection(If(value < 0, Array.Empty(Of Integer)(), {value}))
                End If
            End Set
        End Property

        Public ReadOnly Property SelectedItem As String
            Get
                If _selectedIndex >= 0 AndAlso _selectedIndex < _items.Count Then
                    Return _items(_selectedIndex)
                End If
                Return Nothing
            End Get
        End Property

        Public Property ItemHeight As Single
            Get
                Return _itemHeight
            End Get
            Set(value As Single)
                _itemHeight = value
                RebuildItems()
            End Set
        End Property

        Public Property SelectionColor As Color
            Get
                Return _selectionColor
            End Get
            Set(value As Color)
                _selectionColor = value
                UpdateItemColors()
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(35, 35, 35)
            Size = New Vector2(200, 150)
            Clip = True
            CanSelect = True
            VirtualizationViewport = Me
            _verticalTrack = New RectangleElement(scene, newSpritebatch:=False) With {
                .BackgroundColor = New Color(38, 55, 57), .zIndex = Integer.MaxValue - 1, .isVisible = False, .KeyboardFocusTarget = Me
            }
            _verticalThumb = New RectangleElement(scene, newSpritebatch:=False) With {
                .BackgroundColor = New Color(126, 167, 172), .zIndex = Integer.MaxValue, .isVisible = False, .KeyboardFocusTarget = Me
            }
            Children.Add(_verticalTrack)
            Children.Add(_verticalThumb)
            AddHandler _verticalThumb.MouseLeftDown, Sub(p)
                                                          _verticalDragOffset = _scrollOffset
                                                          scene.CapturePointer(_verticalThumb)
                                                      End Sub
            AddHandler _verticalThumb.MouseLeftUp, Sub(p) scene.ReleasePointerCapture(_verticalThumb)
            AddHandler _verticalThumb.MouseDrag, Sub(current, start)
                                                      Dim travel = _verticalTrack.Size.Y - _verticalThumb.Size.Y
                                                      If travel > 0 AndAlso scene.CapturedPointerElement Is _verticalThumb Then
                                                          ScrollToOffset(_verticalDragOffset + (current.Y - start.Y) * MaximumScrollOffset() / travel)
                                                      End If
                                                  End Sub
            AddHandler _verticalTrack.MouseLeftDown, Sub(p)
                                                          Dim direction = If(p.Y + _verticalTrack.Position.Y < _verticalThumb.Position.Y, -1, 1)
                                                          ScrollToOffset(_scrollOffset + direction * _verticalTrack.Size.Y)
                                                      End Sub
            AddHandler MouseWheel, AddressOf HandleMouseWheel
        End Sub

        Private Sub HandleMouseWheel(delta As Integer, point As Point)
            If Not CanConsumeMouseWheel(delta) Then Return
            ScrollToOffset(_scrollOffset - delta / 120.0F * _itemHeight * 3)
        End Sub

        Private Sub ScrollToOffset(value As Single)
            Dim offset = Math.Clamp(value, 0.0F, MaximumScrollOffset())
            If _scrollOffset = offset Then Return
            _scrollOffset = offset
            Scene.RequestRender()
        End Sub

        Protected Friend Overrides Function CanConsumeMouseWheel(delta As Integer) As Boolean
            Return If(delta > 0, _scrollOffset > 0, delta < 0 AndAlso _scrollOffset < MaximumScrollOffset())
        End Function

        Private Function MaximumScrollOffset() As Single
            If _verticalScrollBarVisibility = 0 Then Return 0
            Return Math.Max(0.0F, ContentHeight - Math.Max(0.0F, Size.Y - HeaderOffset))
        End Function

        Public Sub AddItem(item As String)
            _items.Add(item)
            If _measuredContentHeight > 0 Then _measuredContentHeight += _itemHeight
            AppendItemVisual(_items.Count - 1)
            If WrapItems Then RaiseEvent WrappedItemsExtentChanged()
            ' Child insertion invalidates the list. Resolve the whole batch on
            ' the next scene validation instead of remeasuring every prior row.
        End Sub

        Public Sub RemoveItem(item As String)
            Dim index = _items.IndexOf(item)
            If index >= 0 Then
                _items.RemoveAt(index)
                If _selectedIndex >= _items.Count Then
                    _selectedIndex = _items.Count - 1
                End If
                RebuildItems()
            End If
        End Sub

        Public Sub ClearItems()
            _items.Clear()
            _selectedIndex = -1
            RebuildItems()
        End Sub

        Private Sub RebuildItems()
            selectedIndices.RemoveWhere(Function(index) index >= _items.Count)
            _measuredContentHeight = 0
            deferredItemLayout += 1
            Try
            ' Clear existing elements
            For Each elem In _itemElements
                Children.Remove(elem)
                elem.Dispose()
            Next
            _itemElements.Clear()

            ' Create new item elements
            For i As Integer = 0 To _items.Count - 1
                AppendItemVisual(i)
            Next
            Finally
                deferredItemLayout -= 1
            End Try
            Invalidate()
            If WrapItems Then RaiseEvent WrappedItemsExtentChanged()
        End Sub

        Private Sub AppendItemVisual(index As Integer)
            deferredItemLayout += 1
            Try
                Dim itemBg As New ItemSurface(Me, index) With {
                    .Position = New Vector2(0, index * _itemHeight),
                    .Size = New Vector2(Size.X, _itemHeight),
                    .BackgroundColor = If(selectedIndices.Contains(index), _selectionColor, Color.Transparent)
                }
                itemBg.isEnabled = ItemIsEnabled Is Nothing OrElse ItemIsEnabled(index)

                If ItemVisualFactory IsNot Nothing Then
                    If Not HasVirtualTemplates Then itemBg.Children.Add(ItemVisualFactory(index))
                Else
                    Dim itemText As New TextElement(Scene, newSpriteBatch:=False) With {
                        .Text = _items(index),
                        .ForegroundColor = Color.White,
                        .Margin = New Thickness(6, 2, 0, 0),
                        .isMouseBypassEnabled = True
                    }
                    itemBg.Children.Add(itemText)
                    If ItemAppearance IsNot Nothing Then ItemAppearance.Invoke(index, itemBg, itemText)
                End If
                _itemElements.Add(itemBg)
                Children.Add(itemBg)

            Finally
                deferredItemLayout -= 1
            End Try
        End Sub

        Protected Overrides Sub AlignChildren()
            If deferredItemLayout > 0 OrElse _verticalTrack Is Nothing Then Return
            Dim measuredWrap = HasMeasuredWrappedTemplates
            If measuredWrap Then
                If measuredWrappedSlots.Length <> _itemElements.Count Then ReDim measuredWrappedSlots(_itemElements.Count - 1)
                _measuredContentHeight = ComputeMeasuredWrap(Size.X, measuredWrappedSlots).Y
            End If
            Dim viewportHeight = Math.Max(0.0F, Size.Y - HeaderOffset)
            Dim trackWidth = Math.Min(VerticalScrollBarWidth, Math.Max(0.0F, Size.X))
            Dim showBar = ShouldShowVerticalScrollBar(viewportHeight)
            Dim itemsWidth = Math.Max(0.0F, Size.X - If(showBar AndAlso Not WrapItems, trackWidth, 0.0F))
            _scrollOffset = Math.Clamp(_scrollOffset, 0.0F, MaximumScrollOffset())
            If _headerVisual IsNot Nothing Then
                _headerVisual.Position = Position
                _headerVisual.Size = New Vector2(itemsWidth, HeaderHeight)
            End If
            Dim top As Single
            Dim rowWidth = If(WrapItems, WrappedItemWidth(Size.X), If(ItemsOrientation = Orientation.Horizontal, ItemWidth, itemsWidth))
            Dim virtualTemplates = HasVirtualTemplates
            Dim attached = Not virtualTemplates OrElse (Scene IsNot Nothing AndAlso Scene.Elements.Contains(Me))
            Dim ancestor = Parent
            While attached AndAlso ancestor IsNot Nothing
                attached = ancestor.isVisible
                ancestor = ancestor.Parent
            End While
            If virtualTemplates AndAlso attached Then
                Dim frame = Scene.gameTime.TotalGameTime.Ticks
                If templateFrame <> frame Then
                    templateFrame = frame
                    templateMilliseconds = 0
                End If
            End If
            Dim pendingTemplates = False
            For index = 0 To _itemElements.Count - 1
                Dim item = _itemElements(index)
                Dim height = If(measuredWrap, measuredWrappedSlots(index).Size.Y, If(virtualTemplates, Math.Max(_itemHeight, estimatedTemplateHeight), _itemHeight))
                Dim width = If(measuredWrap, measuredWrappedSlots(index).Size.X, rowWidth)
                Dim nearViewport = attached AndAlso top + height >= _scrollOffset - 64 AndAlso top <= _scrollOffset + Size.Y + 64
                If virtualTemplates AndAlso nearViewport AndAlso item.Children.Count = 0 Then
                    If scrollingItemIntoView OrElse templateMilliseconds < TemplateBudgetMilliseconds Then
                        Dim started = Diagnostics.Stopwatch.GetTimestamp()
                        item.Children.Add(ItemVisualFactory(index))
                        templateMilliseconds += Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds
                    Else
                        pendingTemplates = True
                    End If
                ElseIf virtualTemplates AndAlso Not nearViewport AndAlso item.Children.Count > 0 Then
                    Dim previousView = item.Children(0)
                    item.Children.Remove(previousView)
                    If ReleaseItemVisual IsNot Nothing Then ReleaseItemVisual.Invoke(index, previousView)
                    previousView.Dispose()
                End If
                If ItemVisualFactory IsNot Nothing AndAlso item.Children.Count > 0 Then
                    Dim view = item.Children(0)
                    If Not WrapItems AndAlso ItemsOrientation = Orientation.Vertical Then
                        Dim desired = If(view.ImportedMeasure Is Nothing, view.Size, view.ImportedMeasure.Invoke(Math.Max(1, rowWidth)))
                        If Single.IsFinite(desired.Y) Then height = Math.Max(_itemHeight, desired.Y)
                        If virtualTemplates Then estimatedTemplateHeight = height
                    End If
                    If view.ImportedMeasure IsNot Nothing Then view.Size = New Vector2(width, height)
                End If
                Dim location = If(WrapItems OrElse ItemsOrientation = Orientation.Horizontal, ItemLocation(index), New Vector2(0, top))
                item.Position = Position + location + New Vector2(0, HeaderOffset - _scrollOffset)
                item.Size = New Vector2(width, height)
                top += height
            Next
            If Not WrapItems AndAlso ItemsOrientation = Orientation.Vertical Then _measuredContentHeight = top
            Dim correctedOffset = Math.Clamp(_scrollOffset, 0.0F, MaximumScrollOffset())
            Dim correctedVisible = ShouldShowVerticalScrollBar(viewportHeight)
            UpdateVerticalScrollBar(viewportHeight, trackWidth, correctedVisible)
            If pendingTemplates OrElse correctedOffset <> _scrollOffset OrElse correctedVisible <> showBar Then Scene.RequestRender()
            _scrollOffset = correctedOffset
        End Sub

        Private Function ShouldShowVerticalScrollBar(viewportHeight As Single) As Boolean
            Return viewportHeight > 0 AndAlso Size.X > 0 AndAlso
                (_verticalScrollBarVisibility = 3 OrElse (_verticalScrollBarVisibility = 1 AndAlso ContentHeight > viewportHeight))
        End Function

        Private Sub UpdateVerticalScrollBar(viewportHeight As Single, trackWidth As Single, show As Boolean)
            _verticalTrack.isVisible = show
            _verticalThumb.isVisible = show
            If Not show Then Return

            Dim maximum = MaximumScrollOffset()
            Dim positionOnTrack = New Vector2(Position.X + Size.X - trackWidth, Position.Y + HeaderOffset)
            Dim thumbHeight = If(maximum > 0, Math.Clamp(viewportHeight * viewportHeight / ContentHeight,
                Math.Min(20.0F, viewportHeight), viewportHeight), viewportHeight)
            Dim thumbOffset = If(maximum > 0, Math.Clamp(_scrollOffset / maximum, 0.0F, 1.0F) * (viewportHeight - thumbHeight), 0.0F)
            _verticalTrack.Position = positionOnTrack
            _verticalTrack.Size = New Vector2(trackWidth, viewportHeight)
            _verticalThumb.Position = positionOnTrack + New Vector2(0, thumbOffset)
            _verticalThumb.Size = New Vector2(trackWidth, thumbHeight)
            _verticalTrack.isMouseBypassEnabled = maximum <= 0
            _verticalThumb.isMouseBypassEnabled = maximum <= 0
        End Sub

        Public Sub ScrollIntoView(index As Integer)
            If index < 0 OrElse index >= _items.Count Then Throw New ArgumentOutOfRangeException(NameOf(index))
            ' Explicit scroll requests rely on both layout passes to measure their destination.
            Dim wasScrolling = scrollingItemIntoView
            scrollingItemIntoView = True
            Try
                AlignChildren()
                Dim top = ItemLocation(index).Y
                If top < _scrollOffset Then _scrollOffset = top
                Dim viewportHeight = Math.Max(0.0F, Size.Y - HeaderOffset)
                Dim height = If(index < _itemElements.Count, _itemElements(index).Size.Y, _itemHeight)
                If top + height > _scrollOffset + viewportHeight Then _scrollOffset = top + height - viewportHeight
                _scrollOffset = Math.Clamp(_scrollOffset, 0.0F, MaximumScrollOffset())
                AlignChildren()
            Finally
                scrollingItemIntoView = wasScrolling
            End Try
        End Sub

        Private Sub UpdateItemColors()
            For i As Integer = 0 To _itemElements.Count - 1
                _itemElements(i).BackgroundColor = If(selectedIndices.Contains(i), _selectionColor, Color.Transparent)
            Next
        End Sub
    End Class

    ''' <summary>
    ''' A TabControl with multiple tabs.
    ''' </summary>
    Public Class TabControl
        Inherits RectangleElement

        Private _tabs As New List(Of TabItem)
        Private _selectedIndex As Integer = -1
        Private _tabHeaderHeight As Single = 32.0F
        Friend Property SizeImportedHeadersToContent As Boolean
        Private _tabHeaders As New List(Of Button)
        Private _headersByTabIndex As Button() = Array.Empty(Of Button)()
        Private _contentArea As RectangleElement
        Private ReadOnly _contentSlots As New Dictionary(Of SceneElement, TabContentSlot)(ReferenceEqualityComparer.Instance)
        Private _selectedContentSlot As TabContentSlot

        Private NotInheritable Class TabContentSlot
            Inherits RectangleElement

            Public Sub New(scene As Scene, content As SceneElement)
                MyBase.New(scene)
                BackgroundColor = Color.Transparent
                Padding = New Thickness(0)
                isMouseBypassEnabled = True
                Children.Add(content)
            End Sub

            ' SelectionChanged observers may measure the new tab before the next layout pass.
            Public Sub SetTabViewport(area As RectangleElement)
                Position = area.Position
                Size = area.Size
                AlignChildren()
            End Sub

            Protected Overrides Sub AlignChildren()
                If Children.Count = 0 Then Return
                Children(0).Position = Position
                Children(0).Size = Size
            End Sub

            Public Overrides Function GetCopyText() As String
                Return If(isVisible, MyBase.GetCopyText(), String.Empty)
            End Function
        End Class

        Public Event SelectionChanged(sender As TabControl, selectedIndex As Integer)

        Public ReadOnly Property Tabs As List(Of TabItem)
            Get
                Return _tabs
            End Get
        End Property

        Public Property SelectedIndex As Integer
            Get
                Return _selectedIndex
            End Get
            Set(value As Integer)
                If value = _selectedIndex Then Return
                If value >= -1 AndAlso value < _tabs.Count Then
                    Dim previousIndex = _selectedIndex
                    _selectedIndex = value
                    UpdateHeaderSelection(previousIndex)
                    UpdateHeaderSelection(_selectedIndex)
                    MountSelectedContent()
                    RaiseEvent SelectionChanged(Me, _selectedIndex)
                End If
            End Set
        End Property

        Public Sub SetTabs(tabs As IEnumerable(Of TabItem))
            SetTabs(tabs, Nothing)
        End Sub

        Friend Sub SetTabs(tabs As IEnumerable(Of TabItem), requestedIndex As Integer?)
            Dim previousIndex = _selectedIndex
            Dim previousContent = SelectedContent()
            _tabs = tabs.ToList()
            If requestedIndex.HasValue Then
                _selectedIndex = requestedIndex.Value
            ElseIf previousContent IsNot Nothing Then
                Dim retainedIndex = _tabs.FindIndex(Function(tab) tab.Content Is previousContent AndAlso tab.IsVisible)
                If retainedIndex >= 0 Then _selectedIndex = retainedIndex
            End If
            If _selectedIndex < 0 OrElse _selectedIndex >= _tabs.Count OrElse Not _tabs(_selectedIndex).IsVisible Then
                _selectedIndex = _tabs.FindIndex(Function(tab) tab.IsVisible)
            End If
            PruneContentSlots()
            RebuildHeaders()
            MountSelectedContent()
            If previousIndex <> _selectedIndex OrElse previousContent IsNot SelectedContent() Then RaiseEvent SelectionChanged(Me, _selectedIndex)
        End Sub
        Public Property TabHeaderHeight As Single
            Get
                Return _tabHeaderHeight
            End Get
            Set(value As Single)
                If _tabHeaderHeight = value Then Return
                _tabHeaderHeight = value
                AlignChildren()
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(40, 40, 40)
            Size = New Vector2(400, 300)

            _contentArea = New RectangleElement(scene) With {
                .BackgroundColor = New Color(30, 30, 30)
            }
            Children.Add(_contentArea)
        End Sub

        Public Sub AddTab(header As String, content As SceneElement)
            Dim tab As New TabItem With {
                .Header = header,
                .Content = content
            }
            _tabs.Add(tab)

            If _selectedIndex < 0 Then
                _selectedIndex = 0
            End If

            RebuildHeaders()
            MountSelectedContent()
        End Sub

        Public Sub RemoveTab(index As Integer)
            If index >= 0 AndAlso index < _tabs.Count Then
                _tabs.RemoveAt(index)
                If _selectedIndex >= _tabs.Count Then
                    _selectedIndex = _tabs.Count - 1
                End If
                PruneContentSlots()
                RebuildHeaders()
                MountSelectedContent()
            End If
        End Sub

        Private Sub UpdateHeaderSelection(index As Integer)
            If index < 0 OrElse index >= _headersByTabIndex.Length Then Return
            Dim header = _headersByTabIndex(index)
            If header IsNot Nothing Then
                header.BackgroundColor = If(index = _selectedIndex, New Color(50, 50, 50), New Color(35, 35, 35))
            End If
        End Sub

        Private Sub RebuildHeaders()
            For Each header In _tabHeaders
                For Each child In header.Children.ToArray()
                    If child IsNot header.TextElement Then header.Children.Remove(child)
                Next
                Children.Remove(header)
                header.Dispose()
            Next
            _tabHeaders.Clear()
            _headersByTabIndex = New Button(_tabs.Count - 1) {}

            For i As Integer = 0 To _tabs.Count - 1
                If Not _tabs(i).IsVisible Then Continue For
                Dim index As Integer = i
                Dim header As New Button(Scene)
                header.CornerRadii = New CornerRadii(4, 4, 0, 0)
                header.AutoSize = ButtonAutoSize.None
                header.Text = If(_tabs(i).HeaderContent Is Nothing, _tabs(i).Header, String.Empty)
                Dim customHeader = _tabs(i).HeaderContent
                If customHeader IsNot Nothing Then header.Children.Add(customHeader)
                If SizeImportedHeadersToContent Then
                    ' The header layout supplies the insets around the caption.
                    header.TextElement.Padding = New Thickness(0)
                    header.TextElement.UseXamlTextLayout = True
                    header.TextElement.TextTrimming = TextTrimming.CharacterEllipsis
                    header.TextElement.TextAlignment = HorizontalAlignment.Center
                    header.ImportedLayout = Sub() ArrangeImportedHeader(header, customHeader)
                End If
                header.isEnabled = _tabs(i).IsEnabled

                AddHandler header.MouseLeftClick, Sub(p)
                                                      SelectedIndex = index
                                                  End Sub

                _tabHeaders.Add(header)
                _headersByTabIndex(i) = header
                UpdateHeaderSelection(i)
                Children.Add(header)
            Next
            AlignChildren()
        End Sub

        Private Function SelectedContent() As SceneElement
            Return If(_selectedIndex >= 0 AndAlso _selectedIndex < _tabs.Count, _tabs(_selectedIndex).Content, Nothing)
        End Function

        Private Sub MountSelectedContent()
            Dim content = SelectedContent()
            Dim nextSlot As TabContentSlot = Nothing
            If content IsNot Nothing AndAlso Not _contentSlots.TryGetValue(content, nextSlot) Then
                nextSlot = New TabContentSlot(Scene, content)
                _contentSlots.Add(content, nextSlot)
                _contentArea.Children.Add(nextSlot)
            End If
            If _selectedContentSlot Is nextSlot Then Return

            Dim previousSlot = _selectedContentSlot
            _selectedContentSlot = nextSlot
            If previousSlot IsNot Nothing Then previousSlot.isVisible = False

            If nextSlot IsNot Nothing Then
                nextSlot.SetTabViewport(_contentArea)
                nextSlot.isVisible = True
                Scene.SetInactiveTabContent(nextSlot, False)
            End If
            If previousSlot IsNot Nothing Then Scene.SetInactiveTabContent(previousSlot, True)
        End Sub

        Private Sub PruneContentSlots()
            If _contentSlots.Count = 0 Then Return
            Dim retained As New HashSet(Of SceneElement)(_tabs.Select(Function(tab) tab.Content), ReferenceEqualityComparer.Instance)
            For Each entry In _contentSlots.ToArray()
                If retained.Contains(entry.Key) Then Continue For
                Dim slot = entry.Value
                If _selectedContentSlot Is slot Then _selectedContentSlot = Nothing
                Scene.SetInactiveTabContent(slot, False)
                ' The caller's tab content may be reused in a different tab.
                slot.Children.Remove(entry.Key)
                _contentArea.Children.Remove(slot)
                slot.Dispose()
                _contentSlots.Remove(entry.Key)
            Next
        End Sub

        Protected Overrides Sub AlignChildren()
            If SizeImportedHeadersToContent Then
                ArrangeImportedHeaders()
            Else
                ArrangeUniformHeaders()
            End If
            _contentArea.Position = New Vector2(Position.X, Position.Y + _tabHeaderHeight)
            _contentArea.Size = New Vector2(Size.X, Math.Max(0, Size.Y - _tabHeaderHeight))
            If _selectedContentSlot IsNot Nothing Then
                _selectedContentSlot.SetTabViewport(_contentArea)
            End If
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso Not IsDisposed Then
                For Each slot In _contentSlots.Values
                    Scene.SetInactiveTabContent(slot, False)
                Next
                _contentSlots.Clear()
                _selectedContentSlot = Nothing
            End If
            MyBase.Dispose(disposing)
        End Sub

        Private Sub ArrangeUniformHeaders()
            Dim tabWidth As Single = If(_tabHeaders.Count = 0, Size.X, Size.X / _tabHeaders.Count)
            For index = 0 To _tabHeaders.Count - 1
                _tabHeaders(index).Position = New Vector2(Position.X + index * tabWidth, Position.Y)
                _tabHeaders(index).Size = New Vector2(tabWidth, _tabHeaderHeight)
                Dim header = _tabHeaders(index)
                For Each child In header.Children.Where(Function(element) element IsNot header.TextElement)
                    child.Position = header.Position + New Vector2(6, 2)
                Next
            Next
        End Sub

        Private Sub ArrangeImportedHeaders()
            If _tabHeaders.Count = 0 Then Return
            Dim widths(_tabHeaders.Count - 1) As Single
            Dim totalWidth As Single
            For index = 0 To _tabHeaders.Count - 1
                Dim header = _tabHeaders(index)
                Dim custom = header.Children.FirstOrDefault(Function(child) child IsNot header.TextElement)
                Dim desired = MeasureHeader(header, custom)
                widths(index) = Math.Max(1.0F, desired.X + 12)
                totalWidth += widths(index)
            Next
            Dim scale = Math.Min(1.0F, Math.Max(0.0F, Size.X) / totalWidth)
            Dim left = Position.X
            For index = 0 To _tabHeaders.Count - 1
                Dim header = _tabHeaders(index)
                Dim width = widths(index) * scale
                header.Position = New Vector2(left, Position.Y)
                header.Size = New Vector2(width, _tabHeaderHeight)
                left += width
            Next
        End Sub

        Private Function MeasureHeader(header As Button, custom As SceneElement) As Vector2
            If custom IsNot Nothing Then
                Return If(custom.ImportedMeasure Is Nothing, custom.Size, custom.ImportedMeasure.Invoke(Single.MaxValue))
            End If
            Return Scene.MeasureText(header.Font, header.Text) * header.TextElement.FontScale
        End Function

        Private Sub ArrangeImportedHeader(header As Button, custom As SceneElement)
            Const horizontalPadding As Single = 6
            Const verticalPadding As Single = 2
            Dim width = Math.Max(0.0F, header.Size.X - horizontalPadding * 2)
            Dim height = Math.Max(0.0F, header.Size.Y - verticalPadding * 2)
            Dim child = If(custom, header.TextElement)
            Dim desired = MeasureHeader(header, custom)
            Dim childHeight = Math.Min(height, desired.Y)
            If custom Is Nothing Then header.TextElement.TextWrapping = TextWrapping.NoWrap
            child.Position = header.Position + New Vector2(horizontalPadding, Math.Max(verticalPadding, (header.Size.Y - childHeight) / 2))
            child.Size = New Vector2(width, childHeight)
        End Sub
    End Class

    ''' <summary>
    ''' Represents a single tab in a TabControl.
    ''' </summary>
    Public Class TabItem
        Public Property Header As String
        Public Property HeaderContent As SceneElement
        Public Property Content As SceneElement
        Public Property IsVisible As Boolean = True
        Public Property IsEnabled As Boolean = True
    End Class

    ''' <summary>
    ''' A ScrollViewer control that provides scrolling for content larger than its viewport.
    ''' </summary>
    Public Class ScrollViewer
        Inherits RectangleElement

        Private _content As SceneElement
        Private _scrollOffset As Vector2 = Vector2.Zero
        Private _verticalScrollbar As RectangleElement
        Private _horizontalScrollbar As RectangleElement
        Private _verticalTrack, _horizontalTrack As RectangleElement
        Private _verticalDragOffset, _horizontalDragOffset As Single
        Private _scrollbarWidth As Single = 12.0F
        Private _canScrollVertically As Boolean = True
        Private _canScrollHorizontally As Boolean = False
        Private _verticalVisibility As Integer = 1
        Private _horizontalVisibility As Integer = 0
        Private _scrollVelocity As Vector2 = Vector2.Zero

        ''' <summary>Scrollbar thickness in layout pixels, for both axes.</summary>
        Public Property ScrollBarThickness As Single
            Get
                Return _scrollbarWidth
            End Get
            Set(value As Single)
                If Not Single.IsFinite(value) OrElse value <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                If _scrollbarWidth = value Then Return
                _scrollbarWidth = value
                AlignChildren()
                Scene?.RequestRender()
            End Set
        End Property

        ' Values match Disabled, Auto, Hidden, Visible. Hidden retains scrolling.
        Public Property VerticalScrollBarVisibility As Integer
            Get
                Return _verticalVisibility
            End Get
            Set(value As Integer)
                If value < 0 OrElse value > 3 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _verticalVisibility = value
                _canScrollVertically = value <> 0
                ClampScrollOffset()
                UpdateContentPosition()
                UpdateScrollbars()
            End Set
        End Property

        Public Property HorizontalScrollBarVisibility As Integer
            Get
                Return _horizontalVisibility
            End Get
            Set(value As Integer)
                If value < 0 OrElse value > 3 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _horizontalVisibility = value
                _canScrollHorizontally = value <> 0
                ClampScrollOffset()
                UpdateContentPosition()
                UpdateScrollbars()
            End Set
        End Property

        Public ReadOnly Property VerticalScrollBarIsVisible As Boolean
            Get
                Return _verticalScrollbar IsNot Nothing AndAlso _verticalScrollbar.isVisible
            End Get
        End Property

        Public ReadOnly Property HorizontalScrollBarIsVisible As Boolean
            Get
                Return _horizontalScrollbar IsNot Nothing AndAlso _horizontalScrollbar.isVisible
            End Get
        End Property

        Private Function Viewport() As Vector2
            Dim showVertical = _verticalVisibility = 3
            Dim showHorizontal = _horizontalVisibility = 3
            For pass = 0 To 2
                If _content IsNot Nothing Then
                    If _verticalVisibility = 1 Then showVertical = _content.Size.Y > Math.Max(0, Size.Y - If(showHorizontal, _scrollbarWidth, 0))
                    If _horizontalVisibility = 1 Then showHorizontal = _content.Size.X > Math.Max(0, Size.X - If(showVertical, _scrollbarWidth, 0))
                End If
            Next
            Return New Vector2(Math.Max(0, Size.X - If(showVertical, _scrollbarWidth, 0)), Math.Max(0, Size.Y - If(showHorizontal, _scrollbarWidth, 0)))
        End Function

        Public ReadOnly Property ScrollableSize As Vector2
            Get
                If _content Is Nothing Then Return Vector2.Zero
                Dim available = Viewport()
                Return New Vector2(If(_canScrollHorizontally, Math.Max(0, _content.Size.X - available.X), 0), If(_canScrollVertically, Math.Max(0, _content.Size.Y - available.Y), 0))
            End Get
        End Property

        Public Property Content As SceneElement
            Get
                Return _content
            End Get
            Set(value As SceneElement)
                If _content IsNot Nothing Then
                    Children.Remove(_content)
                End If
                _content = value
                If _content IsNot Nothing Then
                    Children.Add(_content)
                End If
                UpdateScrollbars()
            End Set
        End Property

        Public Property ScrollOffset As Vector2
            Get
                Return _scrollOffset
            End Get
            Set(value As Vector2)
                ScrollTo(value)
            End Set
        End Property

        Public Property CanScrollVertically As Boolean
            Get
                Return _canScrollVertically
            End Get
            Set(value As Boolean)
                _canScrollVertically = value
                _verticalVisibility = If(value, 1, 0)
                UpdateScrollbars()
            End Set
        End Property

        Public Property CanScrollHorizontally As Boolean
            Get
                Return _canScrollHorizontally
            End Get
            Set(value As Boolean)
                _canScrollHorizontally = value
                _horizontalVisibility = If(value, 1, 0)
                UpdateScrollbars()
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(30, 30, 30)
            Clip = True
            _verticalTrack = New RectangleElement(scene) With {.BackgroundColor = New Color(38, 55, 57), .zIndex = Integer.MaxValue - 1, .isVisible = False}
            _horizontalTrack = New RectangleElement(scene) With {.BackgroundColor = New Color(38, 55, 57), .zIndex = Integer.MaxValue - 1, .isVisible = False}
            Children.Add(_verticalTrack)
            Children.Add(_horizontalTrack)

            _verticalScrollbar = New RectangleElement(scene) With {
                .BackgroundColor = New Color(126, 167, 172),
                .zIndex = Integer.MaxValue,
                .isVisible = False
            }
            Children.Add(_verticalScrollbar)

            _horizontalScrollbar = New RectangleElement(scene) With {
                .BackgroundColor = New Color(126, 167, 172),
                .zIndex = Integer.MaxValue,
                .isVisible = False
            }
            Children.Add(_horizontalScrollbar)
            AddHandler _verticalScrollbar.MouseLeftDown, Sub(p)
                                                            StopScrolling()
                                                            _verticalDragOffset = _scrollOffset.Y
                                                            scene.CapturePointer(_verticalScrollbar)
                                                        End Sub
            AddHandler _horizontalScrollbar.MouseLeftDown, Sub(p)
                                                              StopScrolling()
                                                              _horizontalDragOffset = _scrollOffset.X
                                                              scene.CapturePointer(_horizontalScrollbar)
                                                          End Sub
            AddHandler _verticalScrollbar.MouseLeftUp, Sub(p) scene.ReleasePointerCapture(_verticalScrollbar)
            AddHandler _horizontalScrollbar.MouseLeftUp, Sub(p) scene.ReleasePointerCapture(_horizontalScrollbar)
            AddHandler _verticalScrollbar.MouseDrag, Sub(current, start)
                                                        Dim travel = _verticalTrack.Size.Y - _verticalScrollbar.Size.Y
                                                        If travel > 0 Then ScrollTo(New Vector2(_scrollOffset.X, _verticalDragOffset + (current.Y - start.Y) * Math.Max(0, _content.Size.Y - _verticalTrack.Size.Y) / travel))
                                                    End Sub
            AddHandler _horizontalScrollbar.MouseDrag, Sub(current, start)
                                                          Dim travel = _horizontalTrack.Size.X - _horizontalScrollbar.Size.X
                                                          If travel > 0 Then ScrollTo(New Vector2(_horizontalDragOffset + (current.X - start.X) * Math.Max(0, _content.Size.X - _horizontalTrack.Size.X) / travel, _scrollOffset.Y))
                                                      End Sub
            AddHandler _verticalTrack.MouseLeftDown, Sub(p)
                                                        StopScrolling()
                                                        ScrollBy(New Vector2(0, If(p.Y + _verticalTrack.Position.Y < _verticalScrollbar.Position.Y, -1, 1) * _verticalTrack.Size.Y))
                                                    End Sub
            AddHandler _horizontalTrack.MouseLeftDown, Sub(p)
                                                          StopScrolling()
                                                          ScrollBy(New Vector2(If(p.X + _horizontalTrack.Position.X < _horizontalScrollbar.Position.X, -1, 1) * _horizontalTrack.Size.X, 0))
                                                      End Sub
            AddHandler Me.MouseWheel, AddressOf HandleMouseWheel
        End Sub

        Public ReadOnly Property VerticalThumbBounds As Rectangle
            Get
                Return _verticalScrollbar.Rectangle
            End Get
        End Property

        Public ReadOnly Property HorizontalThumbBounds As Rectangle
            Get
                Return _horizontalScrollbar.Rectangle
            End Get
        End Property

        ''' <summary>Velocity added by one conventional mouse-wheel notch, in pixels per second.</summary>
        Public Property WheelScrollAmount As Single = 900.0F

        ''' <summary>Velocity removed per second while coasting.</summary>
        Public Property ScrollDeceleration As Single = 2600.0F

        ''' <summary>Caps kinetic scrolling so trackpads and free-spin wheels remain controllable.</summary>
        Public Property MaximumScrollVelocity As Single = 3200.0F

        Public ReadOnly Property ScrollVelocity As Vector2
            Get
                Return _scrollVelocity
            End Get
        End Property

        Private Sub HandleMouseWheel(delta As Integer, p As Point)
            If CanConsumeMouseWheel(delta) Then ApplyWheelImpulse(delta)
        End Sub

        Protected Friend Overrides Function CanConsumeMouseWheel(delta As Integer) As Boolean
            If delta = 0 OrElse Not (_canScrollVertically OrElse _canScrollHorizontally) Then Return False
            Dim available = ScrollableSize
            Dim offset = If(_canScrollVertically, _scrollOffset.Y, _scrollOffset.X)
            Dim limit = If(_canScrollVertically, available.Y, available.X)
            Return If(delta > 0, offset > 0, offset < limit)
        End Function

        Public Sub ApplyWheelImpulse(delta As Integer)
            If delta = 0 Then Return
            Dim notches As Single = delta / 120.0F
            Dim impulse = If(Single.IsFinite(WheelScrollAmount), Math.Clamp(WheelScrollAmount, 0, 100000000), 900.0F) / CSng(Mass)
            Dim maximum = If(Single.IsFinite(MaximumScrollVelocity), Math.Clamp(MaximumScrollVelocity, 0, 1000000), 3200.0F)
            If _canScrollVertically Then
                _scrollVelocity.Y = Math.Clamp(_scrollVelocity.Y - notches * impulse, -maximum, maximum)
            ElseIf _canScrollHorizontally Then
                _scrollVelocity.X = Math.Clamp(_scrollVelocity.X - notches * impulse, -maximum, maximum)
            End If
        End Sub

        Public Sub StopScrolling()
            _scrollVelocity = Vector2.Zero
        End Sub

        Public Overrides Sub Tick(gameTime As GameTime)
            MyBase.Tick(gameTime)
            Dim elapsed = CSng(gameTime.ElapsedGameTime.TotalSeconds)
            If Not Single.IsFinite(elapsed) OrElse elapsed <= 0 OrElse _scrollVelocity = Vector2.Zero Then Return

            Dim before = _scrollOffset
            If FrictionType = Global.ProjectZ.Shared.Physics.FrictionType.Geometry Then ReadPhysicsState()
            Dim deceleration = If(Single.IsFinite(ScrollDeceleration), Math.Max(0.0F, ScrollDeceleration), 2600.0F)
            Dim rate = CSng(Math.Clamp(CDbl(deceleration) * PhysicsBody.GetFriction() / 0.5 / Mass, 0, 10000000000))
            Dim nextVelocity As New Vector2(ApproachZero(_scrollVelocity.X, rate * elapsed), ApproachZero(_scrollVelocity.Y, rate * elapsed))
            ' Integrate deceleration over real frame time, including a slow image
            ' frame. Dropping long frames or using initial velocity for the whole
            ' interval makes wheel travel depend on rendering speed.
            Dim timeX = If(rate > 0, Math.Min(elapsed, Math.Abs(_scrollVelocity.X) / rate), elapsed)
            Dim timeY = If(rate > 0, Math.Min(elapsed, Math.Abs(_scrollVelocity.Y) / rate), elapsed)
            Dim travel As New Vector2((_scrollVelocity.X + nextVelocity.X) * 0.5F * timeX, (_scrollVelocity.Y + nextVelocity.Y) * 0.5F * timeY)
            ScrollBy(travel)
            If Math.Abs(_scrollOffset.X - before.X - travel.X) > 0.001F Then nextVelocity.X *= -CSng(Bounce)
            If Math.Abs(_scrollOffset.Y - before.Y - travel.Y) > 0.001F Then nextVelocity.Y *= -CSng(Bounce)
            _scrollVelocity = nextVelocity
        End Sub

        Private Shared Function ApproachZero(value As Single, amount As Single) As Single
            If value > 0 Then Return Math.Max(0.0F, value - amount)
            If value < 0 Then Return Math.Min(0.0F, value + amount)
            Return 0.0F
        End Function

        Public Sub ScrollTo(offset As Vector2)
            _scrollOffset = offset
            ClampScrollOffset()
            UpdateContentPosition()
            UpdateScrollbars()
        End Sub

        Public Sub ScrollBy(delta As Vector2)
            _scrollOffset += delta
            ClampScrollOffset()
            UpdateContentPosition()
            UpdateScrollbars()
        End Sub

        Private Sub ClampScrollOffset()
            If _content Is Nothing Then
                _scrollOffset = Vector2.Zero
                Return
            End If

            Dim available = ScrollableSize
            Dim maxScrollX = available.X
            Dim maxScrollY = available.Y

            _scrollOffset.X = Math.Max(0, Math.Min(_scrollOffset.X, maxScrollX))
            _scrollOffset.Y = Math.Max(0, Math.Min(_scrollOffset.Y, maxScrollY))
        End Sub

        Private Sub UpdateContentPosition()
            If _content IsNot Nothing Then
                _content.Position = Position - _scrollOffset
            End If
        End Sub

        Private Sub UpdateScrollbars()
            If _content Is Nothing Then
                _verticalScrollbar.isVisible = False
                _horizontalScrollbar.isVisible = False
                _verticalTrack.isVisible = False
                _horizontalTrack.isVisible = False
                Return
            End If

            Dim available = Viewport()
            Dim viewportWidth = available.X
            Dim viewportHeight = available.Y

            ' Vertical scrollbar
            If _verticalVisibility = 3 OrElse _verticalVisibility = 1 AndAlso _content.Size.Y > viewportHeight Then
                _verticalScrollbar.isVisible = True
                _verticalTrack.isVisible = True
                _verticalTrack.Position = New Vector2(Position.X + Size.X - _scrollbarWidth, Position.Y)
                _verticalTrack.Size = New Vector2(_scrollbarWidth, Math.Max(0, viewportHeight))
                Dim scrollRatio = If(_content.Size.Y > 0, Math.Min(1, viewportHeight / _content.Size.Y), 1)
                Dim thumbHeight = Math.Min(viewportHeight, Math.Max(20, viewportHeight * scrollRatio))
                Dim thumbOffset = If(_content.Size.Y > viewportHeight, (_scrollOffset.Y / (_content.Size.Y - viewportHeight)) * (viewportHeight - thumbHeight), 0)

                _verticalScrollbar.Position = New Vector2(Position.X + Size.X - _scrollbarWidth, Position.Y + thumbOffset)
                _verticalScrollbar.Size = New Vector2(_scrollbarWidth, thumbHeight)
            Else
                _verticalScrollbar.isVisible = False
                _verticalTrack.isVisible = False
            End If

            ' Horizontal scrollbar
            If _horizontalVisibility = 3 OrElse _horizontalVisibility = 1 AndAlso _content.Size.X > viewportWidth Then
                _horizontalScrollbar.isVisible = True
                _horizontalTrack.isVisible = True
                _horizontalTrack.Position = New Vector2(Position.X, Position.Y + Size.Y - _scrollbarWidth)
                _horizontalTrack.Size = New Vector2(Math.Max(0, viewportWidth), _scrollbarWidth)
                Dim scrollRatio = If(_content.Size.X > 0, Math.Min(1, viewportWidth / _content.Size.X), 1)
                Dim thumbWidth = Math.Min(viewportWidth, Math.Max(20, viewportWidth * scrollRatio))
                Dim thumbOffset = If(_content.Size.X > viewportWidth, (_scrollOffset.X / (_content.Size.X - viewportWidth)) * (viewportWidth - thumbWidth), 0)

                _horizontalScrollbar.Position = New Vector2(Position.X + thumbOffset, Position.Y + Size.Y - _scrollbarWidth)
                _horizontalScrollbar.Size = New Vector2(thumbWidth, _scrollbarWidth)
            Else
                _horizontalScrollbar.isVisible = False
                _horizontalTrack.isVisible = False
            End If
        End Sub

        Protected Overrides Sub AlignChildren()
            If _content IsNot Nothing AndAlso _content.ImportedMeasure IsNot Nothing Then
                ' Imported stacks keep their natural scroll extent, while the
                ' non-scrolling axis follows the viewport instead of a stale
                ' parser default. Re-measure if automatic scrollbars consume space.
                For pass = 0 To 2
                    Dim available = Viewport()
                    Dim desired = _content.ImportedMeasure.Invoke(Math.Max(1, available.X))
                    Dim arranged As New Vector2(If(_canScrollHorizontally, Math.Max(available.X, desired.X), available.X),
                                               If(_canScrollVertically, Math.Max(available.Y, desired.Y), available.Y))
                    If arranged = _content.Size Then Exit For
                    _content.Size = arranged
                Next
            End If
            ClampScrollOffset()
            UpdateContentPosition()
            UpdateScrollbars()
        End Sub
    End Class

    ''' <summary>
    ''' A Separator control - a simple horizontal or vertical line.
    ''' </summary>
    Public Class Separator
        Inherits RectangleElement

        Private _orientation As Orientation = Orientation.Horizontal

        Public Property Orientation As Orientation
            Get
                Return _orientation
            End Get
            Set(value As Orientation)
                _orientation = value
                UpdateSize()
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(80, 80, 80)
            UpdateSize()
        End Sub

        Private Sub UpdateSize()
            If _orientation = Orientation.Horizontal Then
                Size = New Vector2(Size.X, 1)
            Else
                Size = New Vector2(1, Size.Y)
            End If
        End Sub
    End Class

    ''' <summary>
    ''' An Expander control that can show/hide content.
    ''' </summary>
    Public Class Expander
        Inherits RectangleElement

        Private _header As String = "Expander"
        Private _isExpanded As Boolean = True
        Private _content As SceneElement
        Private _headerButton As Button
        Private _contentContainer As RectangleElement
        Private _headerHeight As Single = 28.0F
        Private _expandedHeight As Single = 150.0F

        Public Event ExpandedChanged(sender As Expander, isExpanded As Boolean)
        Public ReadOnly Property HeaderElement As Button
            Get
                Return _headerButton
            End Get
        End Property

        Public Property Header As String
            Get
                Return _header
            End Get
            Set(value As String)
                _header = value
                If _headerButton IsNot Nothing Then
                    _headerButton.Text = If(_isExpanded, "▼ ", "▶ ") & _header
                End If
            End Set
        End Property

        Public Property IsExpanded As Boolean
            Get
                Return _isExpanded
            End Get
            Set(value As Boolean)
                If _isExpanded = value Then Return
                If Not value Then _expandedHeight = Math.Max(Size.Y, _headerHeight)
                _isExpanded = value
                If value Then Size = New Vector2(Size.X, _expandedHeight)
                UpdateExpansion()
                RaiseEvent ExpandedChanged(Me, _isExpanded)
            End Set
        End Property

        Public Property Content As SceneElement
            Get
                Return _content
            End Get
            Set(value As SceneElement)
                If _content IsNot Nothing Then
                    _contentContainer.Children.Remove(_content)
                End If
                _content = value
                If _content IsNot Nothing Then
                    _contentContainer.Children.Add(_content)
                End If
                UpdateExpansion()
            End Set
        End Property

        Public Property HeaderHeight As Single
            Get
                Return _headerHeight
            End Get
            Set(value As Single)
                _headerHeight = value
                UpdateLayout()
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(40, 40, 40)
            Size = New Vector2(200, 150)

            _headerButton = New Button(scene) With {
                .Text = "▼ " & _header,
                .Position = New Vector2(0, 0),
                .Size = New Vector2(Size.X, _headerHeight),
                .BackgroundColor = New Color(50, 50, 50)
            }
            Children.Add(_headerButton)

            AddHandler _headerButton.MouseLeftClick, Sub(p) IsExpanded = Not IsExpanded

            _contentContainer = New RectangleElement(scene) With {
                .BackgroundColor = Color.Transparent,
                .Position = New Vector2(0, _headerHeight)
            }
            Children.Add(_contentContainer)

            UpdateExpansion()
        End Sub

        Private Sub UpdateExpansion()
            If _headerButton IsNot Nothing Then
                _headerButton.Text = If(_isExpanded, "▼ ", "▶ ") & _header
            End If

            If _contentContainer IsNot Nothing Then
                _contentContainer.isVisible = _isExpanded
            End If

            UpdateLayout()
        End Sub

        Protected Overrides Sub AlignChildren()
            UpdateLayout()
        End Sub

        Private Sub UpdateLayout()
            If _headerButton IsNot Nothing Then
                _headerButton.AutoSize = ButtonAutoSize.None
                _headerButton.Position = Position
                _headerButton.Size = New Vector2(Size.X, _headerHeight)
            End If

            If _contentContainer IsNot Nothing Then
                _contentContainer.Position = New Vector2(Position.X, Position.Y + _headerHeight)
                _contentContainer.Size = New Vector2(Size.X, Math.Max(0, Size.Y - _headerHeight))
            End If

            If Not _isExpanded Then
                Size = New Vector2(Size.X, _headerHeight)
            End If
        End Sub
    End Class

    ''' <summary>
    ''' A ToolTip control that can be attached to elements.
    ''' </summary>
    Public Class ToolTip
        Inherits RectangleElement

        Private _content As String = ""
        Private _textElement As TextElement
        Private _showDelay As Single = 0.5F
        Private _hideDelay As Single = 5.0F

        Public Property Content As String
            Get
                Return _content
            End Get
            Set(value As String)
                _content = value
                If _textElement IsNot Nothing Then
                    _textElement.Text = _content
                End If
                UpdateSize()
            End Set
        End Property

        Public Property ShowDelay As Single
            Get
                Return _showDelay
            End Get
            Set(value As Single)
                _showDelay = value
            End Set
        End Property

        Public Property HideDelay As Single
            Get
                Return _hideDelay
            End Get
            Set(value As Single)
                _hideDelay = value
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(30, 30, 30, 240)
            isVisible = False
            isMouseBypassEnabled = True

            _textElement = New TextElement(scene) With {
                .Text = "",
                .ForegroundColor = Color.White,
                .Position = New Vector2(6, 4),
                .isMouseBypassEnabled = True
            }
            Children.Add(_textElement)
        End Sub

        Public Sub Show(position As Vector2)
            Me.Position = position
            _textElement.Position = position + New Vector2(6, 4)
            isVisible = True
        End Sub

        Public Sub Hide()
            isVisible = False
        End Sub

        Private Sub UpdateSize()
            If _textElement IsNot Nothing Then
                Size = New Vector2(_textElement.Size.X + 12, _textElement.Size.Y + 8)
            End If
        End Sub
    End Class

    ''' <summary>
    ''' A GroupBox control with a header border.
    ''' </summary>
    Public Class GroupBox
        Inherits RectangleElement

        Private _header As String = "Group"
        Private _headerText As TextElement
        Private _contentArea As RectangleElement
        Private _headerHeight As Single = 20.0F
        Private _borderColor As Color = New Color(80, 80, 80)

        Public ReadOnly Property HeaderHeight As Single
            Get
                Return _headerHeight
            End Get
        End Property

        Public Property Header As String
            Get
                Return _header
            End Get
            Set(value As String)
                _header = value
                If _headerText IsNot Nothing Then
                    _headerText.Text = _header
                End If
            End Set
        End Property

        Public Property Content As SceneElement
            Get
                If _contentArea.Children.Count > 0 Then
                    Return _contentArea.Children(0)
                End If
                Return Nothing
            End Get
            Set(value As SceneElement)
                _contentArea.Children.Clear()
                If value IsNot Nothing Then
                    _contentArea.Children.Add(value)
                End If
            End Set
        End Property

        Public Shadows Property BorderColor As Color
            Get
                Return _borderColor
            End Get
            Set(value As Color)
                _borderColor = value
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(35, 35, 35)
            Size = New Vector2(200, 150)

            _headerText = New TextElement(scene) With {
                .Text = _header,
                .ForegroundColor = Color.LightGray,
                .Position = New Vector2(10, 2),
                .isMouseBypassEnabled = True
            }
            Children.Add(_headerText)

            _contentArea = New RectangleElement(scene) With {
                .BackgroundColor = Color.Transparent,
                .Position = New Vector2(4, _headerHeight),
                .Size = New Vector2(Size.X - 8, Size.Y - _headerHeight - 4)
            }
            Children.Add(_contentArea)
        End Sub
        Protected Overrides Sub AlignChildren()
            _headerText.Position = New Vector2(Position.X + 10, Position.Y + 2)
            _contentArea.Position = New Vector2(Position.X + 4 + Padding.Left, Position.Y + _headerHeight + Padding.Top)
            _contentArea.Size = New Vector2(Math.Max(0, Size.X - 8 - Padding.Left - Padding.Right), Math.Max(0, Size.Y - _headerHeight - 4 - Padding.Top - Padding.Bottom))
        End Sub
    End Class

    ''' <summary>
    ''' A NumericUpDown control for number input with increment/decrement buttons.
    ''' </summary>
    Public Class NumericUpDown
        Inherits RectangleElement

        Private _value As Double = 0
        Private _minimum As Double = 0
        Private _maximum As Double = 100
        Private _increment As Double = 1
        Private _valueText As TextElement
        Private _upButton As Button
        Private _downButton As Button

        Public Event ValueChanged(sender As NumericUpDown, value As Double)

        Public Property Value As Double
            Get
                Return _value
            End Get
            Set(value As Double)
                Dim newValue = Math.Max(_minimum, Math.Min(_maximum, value))
                If _value <> newValue Then
                    _value = newValue
                    UpdateDisplay()
                    RaiseEvent ValueChanged(Me, _value)
                End If
            End Set
        End Property

        Public Property Minimum As Double
            Get
                Return _minimum
            End Get
            Set(value As Double)
                _minimum = value
                If _value < _minimum Then Me.Value = _minimum
            End Set
        End Property

        Public Property Maximum As Double
            Get
                Return _maximum
            End Get
            Set(value As Double)
                _maximum = value
                If _value > _maximum Then Me.Value = _maximum
            End Set
        End Property

        Public Property Increment As Double
            Get
                Return _increment
            End Get
            Set(value As Double)
                _increment = value
            End Set
        End Property

        Public Sub New(scene As Scene)
            MyBase.New(scene)
            BackgroundColor = New Color(45, 45, 45)
            Size = New Vector2(100, 28)

            Dim buttonWidth As Single = 24

            _valueText = New TextElement(scene) With {
                .Text = "0",
                .ForegroundColor = Color.White,
                .Position = New Vector2(4, 4),
                .isMouseBypassEnabled = True
            }
            Children.Add(_valueText)

            _upButton = New Button(scene) With {
                .Text = "▲",
                .Position = New Vector2(Size.X - buttonWidth, 0),
                .Size = New Vector2(buttonWidth, Size.Y / 2),
                .BackgroundColor = New Color(60, 60, 60)
            }
            Children.Add(_upButton)

            _downButton = New Button(scene) With {
                .Text = "▼",
                .Position = New Vector2(Size.X - buttonWidth, Size.Y / 2),
                .Size = New Vector2(buttonWidth, Size.Y / 2),
                .BackgroundColor = New Color(60, 60, 60)
            }
            Children.Add(_downButton)

            AddHandler _upButton.MouseLeftClick, Sub(p) Value += _increment
            AddHandler _downButton.MouseLeftClick, Sub(p) Value -= _increment

            UpdateDisplay()
        End Sub

        Private Sub UpdateDisplay()
            If _valueText IsNot Nothing Then
                _valueText.Text = _value.ToString("F2")
            End If
        End Sub
        Protected Overrides Sub AlignChildren()
            Dim buttonWidth = Math.Min(24.0F, Size.X)
            _valueText.Position = New Vector2(Position.X + 4, Position.Y + 4)
            _upButton.AutoSize = ButtonAutoSize.None
            _downButton.AutoSize = ButtonAutoSize.None
            _upButton.Position = New Vector2(Position.X + Size.X - buttonWidth, Position.Y)
            _downButton.Position = New Vector2(Position.X + Size.X - buttonWidth, Position.Y + Size.Y / 2)
            _upButton.Size = New Vector2(buttonWidth, Size.Y / 2)
            _downButton.Size = _upButton.Size
        End Sub
    End Class

End Namespace

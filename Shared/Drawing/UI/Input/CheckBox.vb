Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.Shared.Animations.Easing
Imports ProjectZ.Shared.Animations.Properties
Imports ProjectZ.Shared.Content
Imports ProjectZ.Shared.Drawing.UI.Primitives

Namespace [Shared].Drawing.UI.Input

    ''' <summary>
    ''' A checkbox control similar to WPF CheckBox.
    ''' Provides IsChecked property with three-state support (checked, unchecked, indeterminate).
    ''' </summary>
    <Serializable>
    Public Class CheckBox
        Inherits RectangleElement

#Region "Properties"

        ''' <summary>
        ''' Gets or sets whether the checkbox is checked.
        ''' </summary>
        Public Property IsChecked As Boolean?
            Get
                Return _IsChecked
            End Get
            Set(value As Boolean?)
                Dim oldValue = _IsChecked
                _IsChecked = value
                If Not Nullable.Equals(oldValue, _IsChecked) Then
                    UpdateCheckVisual()
                    RaiseEvent CheckedChanged(oldValue, _IsChecked)
                    If _IsChecked = True Then
                        RaiseEvent Checked()
                    ElseIf _IsChecked = False Then
                        RaiseEvent Unchecked()
                    Else
                        RaiseEvent Indeterminate()
                    End If
                End If
            End Set
        End Property
        Private _IsChecked As Boolean? = False

        ''' <summary>
        ''' Gets or sets whether the checkbox supports three states (checked, unchecked, indeterminate).
        ''' </summary>
        Public Property IsThreeState As Boolean = False

        ''' <summary>
        ''' Gets or sets the text content of the checkbox.
        ''' </summary>
        Public Property Content As String
            Get
                Return _Content
            End Get
            Set(value As String)
                _Content = value
                If ContentText IsNot Nothing Then
                    ContentText.Text = _Content
                    UpdateLayout()
                End If
            End Set
        End Property
        Private _Content As String = String.Empty

        ''' <summary>
        ''' Gets or sets the font for the content text.
        ''' </summary>
        Public Property Font As String
            Get
                Return _Font
            End Get
            Set(value As String)
                _Font = value
                If ContentText IsNot Nothing Then
                    ContentText.Font = _Font
                    UpdateLayout()
                End If
            End Set
        End Property
        Private _Font As String = Fonts.SegoeUI.GetResourceName(12)

        ''' <summary>
        ''' Gets or sets the foreground color.
        ''' </summary>
        Public Property ForegroundColor As Color
            Get
                Return _ForegroundColor
            End Get
            Set(value As Color)
                _ForegroundColor = value
                ContentText.ForegroundColor = _ForegroundColor
            End Set
        End Property
        Private _ForegroundColor As Color = Color.White

        ''' <summary>
        ''' Gets or sets the check mark color.
        ''' </summary>
        Public Property CheckColor As Color
            Get
                Return _CheckColor
            End Get
            Set(value As Color)
                _CheckColor = value
                CheckMark.ForegroundColor = _CheckColor
            End Set
        End Property
        Private _CheckColor As Color = Color.White

        ''' <summary>
        ''' Gets or sets the box border color.
        ''' </summary>
        Public Property BoxBorderColor As Color
            Get
                Return _BoxBorderColor
            End Get
            Set(value As Color)
                _BoxBorderColor = value
                CheckBoxBorder.BackgroundColor = _BoxBorderColor
            End Set
        End Property
        Private _BoxBorderColor As New Color(100, 100, 100)

        ''' <summary>
        ''' Gets or sets the box background color when checked.
        ''' </summary>
        Public Property CheckedBackgroundColor As Color
            Get
                Return _CheckedBackgroundColor
            End Get
            Set(value As Color)
                _CheckedBackgroundColor = value
                UpdateCheckVisual()
            End Set
        End Property
        Private _CheckedBackgroundColor As New Color(0, 120, 215)

        ''' <summary>
        ''' Size of the checkbox box.
        ''' </summary>
        Public Property BoxSize As Single = 18.0F
        Public Property VerticalTextAlignment As VerticalAlignment = VerticalAlignment.Center
        Public Property UseWpfLayout As Boolean

#End Region

#Region "Events"

        ''' <summary>
        ''' Raised when the IsChecked property changes.
        ''' </summary>
        Public Event CheckedChanged(oldValue As Boolean?, newValue As Boolean?)

        ''' <summary>
        ''' Raised when the checkbox becomes checked.
        ''' </summary>
        Public Event Checked()

        ''' <summary>
        ''' Raised when the checkbox becomes unchecked.
        ''' </summary>
        Public Event Unchecked()

        ''' <summary>
        ''' Raised when the checkbox becomes indeterminate.
        ''' </summary>
        Public Event Indeterminate()

#End Region

#Region "Child Elements"

        Private CheckBoxBorder As RectangleElement
        Private CheckBoxBackground As RectangleElement
        Private CheckMark As TextElement
        Private ContentText As TextElement
        Private WpfGlyph As CheckBoxGlyph

#End Region

#Region "Constructors"

        Public Sub New(Scene As Scene)
            MyBase.New(Scene)
            Init()
        End Sub

        Public Sub New(Scene As Scene, spriteBatch As SpriteBatch)
            MyBase.New(Scene, spriteBatch)
            Init()
        End Sub

        Public Sub New(Scene As Scene, newSpritebatch As Boolean)
            MyBase.New(Scene, newSpritebatch)
            Init()
        End Sub

        Private Sub Init()
            BackgroundColor = Color.Transparent

            ' Create child elements after base constructor has set Scene and spriteBatch
            CheckBoxBorder = New RectangleElement(Scene, spriteBatch.SpriteBatch) With {
                .isMouseBypassEnabled = True,
                .BackgroundColor = _BoxBorderColor
            }

            CheckBoxBackground = New RectangleElement(Scene, spriteBatch.SpriteBatch) With {
                .isMouseBypassEnabled = True,
                .BackgroundColor = New Color(30, 30, 30)
            }

            CheckMark = New TextElement(Scene, spriteBatch.SpriteBatch) With {
                .isMouseBypassEnabled = True,
                .VerticalAlign = VerticalAlignment.Center,
                .isVisible = False,
                .Text = ChrW(&H2713),
                .Font = Fonts.SegoeUI.GetResourceName(12),
                .ForegroundColor = _CheckColor
            }

            ContentText = New TextElement(Scene, spriteBatch.SpriteBatch) With {
                .isMouseBypassEnabled = True,
                .VerticalAlign = VerticalAlignment.Center,
                .ForegroundColor = _ForegroundColor
            }

            Children.Add(CheckBoxBorder)
            Children.Add(CheckBoxBackground)
            Children.Add(CheckMark)
            WpfGlyph = New CheckBoxGlyph(Scene, Me) With {.isMouseBypassEnabled = True, .isVisible = False}
            Children.Add(WpfGlyph)
            Children.Add(ContentText)
            AddHandler Me.MouseLeftClick, AddressOf OnClick
            UpdateLayout()
        End Sub

#End Region

#Region "Methods"

        Private Sub OnClick(p As Point)
            If Not isEnabled Then Return
            If IsThreeState Then
                If UseWpfLayout Then
                    If Not _IsChecked.HasValue Then
                        IsChecked = False
                    ElseIf _IsChecked.Value Then
                        IsChecked = Nothing
                    Else
                        IsChecked = True
                    End If
                ElseIf _IsChecked Is Nothing Then
                    IsChecked = True
                ElseIf _IsChecked = True Then
                    IsChecked = False
                Else
                    IsChecked = Nothing
                End If
            Else
                IsChecked = Not _IsChecked.GetValueOrDefault(False)
            End If
        End Sub

        Private Sub UpdateLayout() Handles Me.RectangleChanged
            ' Skip if child elements are not yet initialized
            If CheckBoxBorder Is Nothing Then Return
            If UseWpfLayout Then
                ArrangeWpfContent()
                Return
            End If

            Dim borderThickness As Single = 2.0F

            CheckBoxBorder.Position = Position + New Vector2(0, (Size.Y - BoxSize) / 2.0F)
            CheckBoxBorder.Size = New Vector2(BoxSize, BoxSize)

            CheckBoxBackground.Position = Position + New Vector2(borderThickness, (Size.Y - BoxSize) / 2.0F + borderThickness)
            CheckBoxBackground.Size = New Vector2(BoxSize - borderThickness * 2, BoxSize - borderThickness * 2)

            ' Text glyphs have line-height/baseline metrics; a padded 14px rectangle
            ' places the check below the box. Center its measured glyph instead.
            Dim markSize = Scene.MeasureText(CheckMark.Font, CheckMark.Text)
            CheckMark.Position = Position + New Vector2((BoxSize - markSize.X) / 2, (Size.Y - markSize.Y) / 2)
            CheckMark.Size = markSize

            Dim textSize = Scene.MeasureText(ContentText.Font, If(String.IsNullOrEmpty(Content), " ", Content))
            ContentText.Position = Position + New Vector2(BoxSize + 8.0F, (Size.Y - textSize.Y) / 2)
            ContentText.Size = textSize
        End Sub

        Friend Function MeasureContent() As Vector2
            Dim caption = Scene.MeasureText(ContentText.Font, Content)
            Dim gap = If(String.IsNullOrEmpty(Content), 0.0F, 8.0F)
            Return New Vector2(BoxSize + gap + caption.X, Math.Max(BoxSize, caption.Y))
        End Function

        Private Sub ArrangeWpfContent()
            Dim contentHeight = Math.Max(0.0F, Size.Y - Padding.Top - Padding.Bottom)
            Dim contentWidth = Math.Max(0.0F, Size.X - Padding.Left - Padding.Right)
            Dim actualBoxSize = Math.Min(BoxSize, Math.Min(contentHeight, contentWidth))
            Dim start = Position + New Vector2(Padding.Left, Padding.Top)
            CheckBoxBorder.Position = start + New Vector2(0, (contentHeight - actualBoxSize) / 2)
            CheckBoxBorder.Size = New Vector2(actualBoxSize)
            CheckBoxBorder.CornerRadii = CornerRadii
            CheckBoxBorder.BorderBrush = BorderBrush
            CheckBoxBorder.BorderColor = If(BorderColor = Color.Transparent, BoxBorderColor, BorderColor)
            CheckBoxBorder.BorderThickness = If(BorderThickness > 0, BorderThickness, 1)
            CheckBoxBorder.BackgroundBrush = If(_IsChecked.GetValueOrDefault(), Nothing, BackgroundBrush)
            CheckBoxBorder.BackgroundColor = If(_IsChecked.GetValueOrDefault(), CheckedBackgroundColor,
                If(BackgroundColor = Color.Transparent, New Color(30, 30, 30), BackgroundColor))
            CheckBoxBackground.isVisible = False
            CheckMark.isVisible = False
            WpfGlyph.Position = CheckBoxBorder.Position
            WpfGlyph.Size = CheckBoxBorder.Size
            WpfGlyph.isVisible = Not _IsChecked.HasValue OrElse _IsChecked.Value

            Dim captionOffset = actualBoxSize + 8.0F
            Dim captionSize = Scene.MeasureText(ContentText.Font, Content)
            Dim captionWidth = Math.Max(0.0F, contentWidth - captionOffset)
            Dim captionHeight = Math.Min(contentHeight, captionSize.Y)
            Dim freeHeight = contentHeight - captionHeight
            Dim captionTop = If(VerticalTextAlignment = VerticalAlignment.Top, 0.0F,
                If(VerticalTextAlignment = VerticalAlignment.Bottom, freeHeight, freeHeight / 2))
            ContentText.Padding = New Thickness(0)
            ContentText.TextWrapping = TextWrapping.NoWrap
            ContentText.Clip = True
            ContentText.Position = start + New Vector2(captionOffset, captionTop)
            ContentText.Size = New Vector2(captionWidth, captionHeight)
        End Sub

        Protected Friend Overrides Sub Draw(gameTime As GameTime)
            If Not UseWpfLayout Then
                MyBase.Draw(gameTime)
                Return
            End If
            DrawFocusIndicator()
        End Sub

        Private NotInheritable Class CheckBoxGlyph
            Inherits RectangleElement
            Private ReadOnly owner As CheckBox

            Public Sub New(scene As Scene, owner As CheckBox)
                MyBase.New(scene, owner.spriteBatch.SpriteBatch)
                Me.owner = owner
            End Sub

            Protected Friend Overrides Sub Draw(gameTime As GameTime)
                If Size.X <= 0 Then Return
                If owner.IsChecked.GetValueOrDefault() Then
                    Dim elbow = Position + Size * New Vector2(0.42F, 0.68F)
                    Stroke(Position + Size * New Vector2(0.23F, 0.49F), elbow)
                    Stroke(elbow, Position + Size * New Vector2(0.77F, 0.33F))
                ElseIf Not owner.IsChecked.HasValue Then
                    Stroke(Position + Size * New Vector2(0.27F, 0.5F), Position + Size * New Vector2(0.73F, 0.5F))
                End If
            End Sub

            Private Sub Stroke(start As Vector2, finish As Vector2)
                Dim delta = finish - start
                spriteBatch.Draw(Texture, start, Nothing, ApplyOpacity(owner.CheckColor), CSng(Math.Atan2(delta.Y, delta.X)),
                    New Vector2(0, 0.5F), New Vector2(delta.Length(), Size.X / 9), SpriteEffects.None, 0)
            End Sub
        End Class

        Protected Overrides Sub AlignChildren()
            UpdateLayout()
        End Sub

        Private Sub UpdateCheckVisual()
            ' Skip if child elements are not yet initialized
            If CheckMark Is Nothing Then Return
            If UseWpfLayout Then
                ArrangeWpfContent()
                Scene.RequestRender()
                Return
            End If

            If _IsChecked = True Then
                CheckMark.isVisible = True
                CheckMark.Text = ChrW(&H2713)
                CheckMark.ForegroundColor = _CheckColor
                CheckBoxBackground.BackgroundColor = _CheckedBackgroundColor
            ElseIf _IsChecked = False Then
                CheckMark.isVisible = False
                CheckBoxBackground.BackgroundColor = New Color(30, 30, 30)
            Else
                ' Indeterminate state - show smaller mark
                CheckMark.isVisible = True
                CheckMark.Text = ChrW(&H2014)
                CheckMark.ForegroundColor = New Color(150, 150, 150)
                CheckBoxBackground.BackgroundColor = New Color(60, 60, 60)
            End If
        End Sub

        ''' <summary>
        ''' Toggles the checked state.
        ''' </summary>
        Public Sub Toggle()
            OnClick(Point.Zero)
        End Sub

#End Region

    End Class

End Namespace

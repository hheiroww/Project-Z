Imports Microsoft.Xna.Framework
Imports ProjectZ.Shared.Animations.Properties
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.Shared.Drawing.UI.Primitives

Namespace [Shared].Drawing.UI.Input
    <Serializable>
    Public Class Trackbar
        Inherits RectangleElement

#Region "Properties"

        Public Property ShowTooltip As Boolean = True

        Public Property TrackColor As Color
            Get
                Return SliderBar.BackgroundColor
            End Get
            Set(value As Color)
                SliderBar.BackgroundColor = value
            End Set
        End Property

        Public Property ThumbColor As Color
            Get
                Return Slider.BackgroundColor
            End Get
            Set(value As Color)
                Slider.BackgroundColor = value
            End Set
        End Property

        Public ReadOnly Property IsDragging As Boolean
            Get
                Return MouseDownCheck()
            End Get
        End Property

        Public Property Value As Double
            Get
                Return _Value
            End Get
            Set(value As Double)
                Dim bounded = Math.Max(_MinimumValue, Math.Min(value, _MaximumValue))
                If _Value = bounded Then Return
                _Value = bounded
                RaiseEvent ValueChanged(_Value)
            End Set
        End Property
        Private _Value As Double = 0

        Public Property MinimumValue As Double
            Get
                Return _MinimumValue
            End Get
            Set(value As Double)
                _MinimumValue = value
                If _MaximumValue < value Then _MaximumValue = value
                Me.Value = _Value
                SetInternalChildProperties()
            End Set
        End Property
        Private _MinimumValue As Double = 0

        Public Property MaximumValue As Double
            Get
                Return _MaximumValue
            End Get
            Set(value As Double)
                _MaximumValue = value
                If _MinimumValue > value Then _MinimumValue = value
                Me.Value = _Value
                SetInternalChildProperties()
            End Set
        End Property
        Private _MaximumValue As Double = 100

        Public Property Font As String
            Get
                Return _Font
            End Get
            Set(value As String)
                _Font = value
                SetInternalChildProperties()
            End Set
        End Property
        Private _Font As String = Content.Fonts.SegoeUI.GetResourceName(12)

        Public Property FixedInterval As Boolean = True
        Public Property TickFrequency As Double = 1
        Public Property IsSnapToTickEnabled As Boolean

        Public Property ShowValue As Boolean = True

        Public Overridable Function GetValueDisplayText() As String
            If FixedInterval Then
                Return String.Format("{0:00}", {_Value})
            Else
                Return String.Format("{0:00.00}", {_Value})
            End If
        End Function

#End Region

#Region "Events"

        Public Event ValueChanged(value As Double)
#End Region

#Region "Event Handlers"

        Private Sub Trackbar_MouseMove(currentPoint As Point, lastPoint As Point)
            If MouseDownCheck() Then SetPointerValue(currentPoint.X)
        End Sub

        Private Sub SetPointerValue(x As Single)
            Dim span = Math.Max(1, Size.X - Slider.Size.X - Padding.Left - Padding.Right)
            Dim fraction = Math.Clamp((x - Position.X - Padding.Left - Slider.Size.X / 2) / span, 0, 1)
            Dim selected = MinimumValue + fraction * (MaximumValue - MinimumValue)
            If IsSnapToTickEnabled AndAlso TickFrequency > 0 Then selected = MinimumValue + Math.Round((selected - MinimumValue) / TickFrequency) * TickFrequency
            Value = If(FixedInterval, Math.Round(selected), selected)
        End Sub

        Private Sub SetInternalChildProperties() Handles Me.RectangleChanged, Me.ValueChanged

            ' Slider Bar
            SliderBar.Size = New Vector2(Size.Y / 4)

            ' Slider
            Slider.Size = If(templateThumbSize, New Vector2(16, Math.Max(16, Size.Y)))
            Dim TranslatedX As Double = Animations.DoubleAnimation.Interpolate(Value, MinimumValue, MaximumValue, 0, Size.X - (Slider.Size.X + Padding.Left + Padding.Right))
            If Double.IsNaN(TranslatedX) Then TranslatedX = 0
            Dim topMargin = If(templateThumbSize.HasValue, 0, CInt(Slider.Size.Y / 2 - Size.Y / 2))
            Slider.Margin = New Thickness(CInt(TranslatedX), topMargin, 0, 0)

            ' Display Text
            If DisplayText.isVisible Then
                Dim DisplayString As String = GetValueDisplayText()
                Dim DisplayTextSize As Vector2 = Scene.MeasureText(Font, DisplayString)
                DisplayText.Margin = New Thickness(Slider.Margin.Left + Math.Abs(CInt(DisplayTextSize.X / 2 - Slider.Size.X / 2)), CInt(-DisplayTextSize.Y), 0, 0)
                DisplayText.Text = DisplayString
            End If

        End Sub

        Private templateThumbSize As Vector2?

        Friend Sub SetTemplateThumb(size As Vector2, rounded As Boolean)
            templateThumbSize = size
            Slider.VerticalAlign = VerticalAlignment.Center
            If rounded Then Slider.CornerRadius = size.X / 2
            SetInternalChildProperties()
        End Sub

#End Region

#Region "Child Elements"

        Friend WithEvents SliderBar As New RectangleElement(Scene, spriteBatch.SpriteBatch) With {.VerticalAlign = VerticalAlignment.Center,
                                                                                                  .HorizontalAlign = HorizontalAlignment.Stretch,
                                                                                                  .zIndex = -10}
        Friend WithEvents Slider As New RectangleElement(Scene, spriteBatch.SpriteBatch) With {.BackgroundColor = New Color(100, 100, 100),
                                                                                               .VerticalAlign = VerticalAlignment.Stretch,
                                                                                               .zIndex = -5}
        Friend WithEvents DisplayText As New TextElement(Scene, spriteBatch.SpriteBatch) With {.isMouseBypassEnabled = True,
                                                                                               .OrientationReserve = DisplayReservation.FloatBoth,
                                                                                               .zIndex = 0}

#End Region

#Region "Animation Properties"

        Public ValueProperty As New TrackbarValueProperty(Me)

#End Region

#Region "Constructors"

        Public Sub New(Scene As Scene)
            MyBase.New(Scene)
            Init()
            SetInternalChildProperties()
        End Sub

        Public Sub New(Scene As Scene, spriteBatch As SpriteBatch)
            MyBase.New(Scene, spriteBatch)
            Init()
            SetInternalChildProperties()
        End Sub

        Public Sub New(Scene As Scene, newSpritebatch As Boolean)
            MyBase.New(Scene, newSpritebatch)
            Init()
            SetInternalChildProperties()
        End Sub

        Private Sub Init()
            BackgroundColor = Color.Transparent
            Padding = New Thickness(4)
            ' Do not blend the track through a translucent thumb. The cutout
            ' follows layout, scrolling and dragging without changing hit tests.
            SliderBar.BackgroundCutouts = Function() {Slider.Rectangle}

            ' Keep internal parts ordered relative to the Trackbar itself
            SliderBar.zIndex = Me.zIndex - 10
            Slider.zIndex = Me.zIndex - 5
            DisplayText.zIndex = Me.zIndex

            Children.AddRange({SliderBar, Slider, DisplayText})
            AddHandler Scene.OnMouseMove, AddressOf Trackbar_MouseMove
            AddHandler MouseLeftDown, Sub(p) SetPointerValue(Position.X + p.X)
            AddHandler SliderBar.MouseLeftDown, Sub(p) SetPointerValue(SliderBar.Position.X + p.X)
            AddHandler Slider.MouseLeftDown, Sub(p) SetPointerValue(Slider.Position.X + p.X)
        End Sub

#End Region

        Private Function MouseDownCheck() As Boolean
            Return isMouseDown Or SliderBar.isMouseDown Or Slider.isMouseDown
        End Function

        Protected Friend Overrides Sub Draw(gameTime As GameTime)
            If ShowValue AndAlso MouseDownCheck() Then
                DisplayText.isVisible = True
            Else
                DisplayText.isVisible = False
            End If
            MyBase.Draw(gameTime)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then RemoveHandler Scene.OnMouseMove, AddressOf Trackbar_MouseMove
            MyBase.Dispose(disposing)
        End Sub
    End Class

End Namespace

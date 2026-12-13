Imports Microsoft.Xna.Framework
Imports Forms = System.Windows.Forms

Namespace Windows.Composition
    ''' <summary>Composites Project-Z's GPU frame into a Win32 per-pixel alpha surface.</summary>
    Public NotInheritable Class LayeredSceneWindow
        Inherits Forms.Form

        Private ReadOnly frame As New LayeredWindowFrame()
        Private ReadOnly captionHeight, captionButtonsWidth As Integer
        Private ReadOnly resizable As Boolean
        Private chrome As BorderlessWindowChrome

        Public Sub New(title As String, width As Integer, height As Integer, captionHeight As Integer, captionButtonsWidth As Integer, minWidth As Integer, minHeight As Integer,
                       Optional resizable As Boolean = True)
            Text = title
            Me.captionHeight = captionHeight
            Me.captionButtonsWidth = captionButtonsWidth
            Me.resizable = resizable
            AutoScaleMode = Forms.AutoScaleMode.None
            FormBorderStyle = Forms.FormBorderStyle.None
            StartPosition = Forms.FormStartPosition.CenterScreen
            ClientSize = New Global.System.Drawing.Size(width, height)
            MinimumSize = New Global.System.Drawing.Size(minWidth, minHeight)
        End Sub

        Protected Overrides ReadOnly Property CreateParams As Forms.CreateParams
            Get
                Dim options = MyBase.CreateParams
                options.ExStyle = options.ExStyle Or &H80000 ' WS_EX_LAYERED
                If resizable Then options.Style = options.Style Or &H40000 ' WS_THICKFRAME
                Return options
            End Get
        End Property

        Protected Overrides Function IsInputKey(keyData As Forms.Keys) As Boolean
            Return True
        End Function

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            If resizable Then chrome = New BorderlessWindowChrome(Handle)
        End Sub

        Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
            chrome?.Dispose() : chrome = Nothing
            MyBase.OnHandleDestroyed(e)
        End Sub

        Protected Overrides Sub WndProc(ByRef message As Forms.Message)
            If message.Msg = &H83 AndAlso resizable Then ' WM_NCCALCSIZE
                message.Result = IntPtr.Zero
                Return
            End If
            MyBase.WndProc(message)
            If message.Msg <> &H84 OrElse message.Result <> New IntPtr(1) Then Return
            Dim coordinates = BitConverter.GetBytes(message.LParam.ToInt64())
            Dim point = PointToClient(New Global.System.Drawing.Point(BitConverter.ToInt16(coordinates, 0), BitConverter.ToInt16(coordinates, 2)))
            If point.Y < captionHeight AndAlso point.X < ClientSize.Width - captionButtonsWidth Then message.Result = New IntPtr(2) ' HTCAPTION
        End Sub

        Public Sub Present(pixels As Color(), width As Integer, height As Integer)
            frame.Present(Handle, pixels, width, height)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then frame.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class
End Namespace

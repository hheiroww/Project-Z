Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports ProjectZ.ShaderEditor
Imports ProjectZ.Shared.Content
Imports ProjectZ.Shared.Drawing
Imports ProjectZ.Windows.Composition
Imports Forms = System.Windows.Forms

Namespace Windows.ShaderEditing
    Friend NotInheritable Class ShaderEditorGame
        Inherits Game

        Private ReadOnly graphics As GraphicsDeviceManager
        Private ReadOnly windowSurface As LayeredSceneWindow
        Private ReadOnly documentPath As String
        Private ReadOnly graphJson As String
        Private ReadOnly getAppearance As Func(Of WindowAppearanceSettings)
        Private ReadOnly publish As Action(Of Byte(), String)
        Private ReadOnly shouldClose As Func(Of Boolean)
        Private ReadOnly takeReceipt As Func(Of ShaderGraphReceipt)
        Private ReadOnly hosted, surface, openPresets As Boolean
        Private ReadOnly owner As IntPtr
        Private manager As SceneManager
        Private scene As ShaderEditorScene
        Private sprite As SpriteBatch
        Private frame As RenderTarget2D
        Private pixels As Color()
        Private backdrop As DwmBackdropHost
        Private appliedTheme As WindowAppearanceSettings
        Private revision As Long = -1
        Private nextIdleFrame As Long
        Private frameReady, closing, closeRequestPosted, inFrame As Boolean
        Private failure As Exception

        Friend Sub New(documentPath As String, graphJson As String, getAppearance As Func(Of WindowAppearanceSettings),
                       publish As Action(Of Byte(), String), shouldClose As Func(Of Boolean), takeReceipt As Func(Of ShaderGraphReceipt),
                       hosted As Boolean, surface As Boolean, openPresets As Boolean, owner As IntPtr, title As String)
            Me.documentPath = documentPath
            Me.graphJson = graphJson
            Me.getAppearance = getAppearance
            Me.publish = publish
            Me.shouldClose = shouldClose
            Me.takeReceipt = takeReceipt
            Me.hosted = hosted
            Me.surface = surface
            Me.openPresets = openPresets
            Me.owner = owner
            Window.Title = "Project-Z shader rendering device " & Environment.ProcessId.ToString(Globalization.CultureInfo.InvariantCulture)
            IsFixedTimeStep = False
            InactiveSleepTime = TimeSpan.Zero
            IsMouseVisible = True
            Dim work = If(owner = IntPtr.Zero, Forms.Screen.PrimaryScreen, Forms.Screen.FromHandle(owner)).WorkingArea
            Dim width = Math.Clamp(work.Width - 80, 1010, 1380), height = Math.Clamp(work.Height - 84, 560, 790)
            windowSurface = New LayeredSceneWindow(If(String.IsNullOrWhiteSpace(title), "Shader Editor · Project-Z", title), width, height, 43, 130, 1010, 560)
            graphics = New GraphicsDeviceManager(Me) With {
                .PreferredBackBufferWidth = width, .PreferredBackBufferHeight = height, .GraphicsProfile = GraphicsProfile.HiDef,
                .SynchronizeWithVerticalRetrace = False, .PreferMultiSampling = False}
            AddHandler windowSurface.FormClosing, AddressOf WindowClosing
        End Sub

        Public Shadows Sub Run()
            Dim handle = windowSurface.Handle
            If owner <> IntPtr.Zero Then
                Marshal.SetLastPInvokeError(0)
                Dim previous = SetWindowLongPtr(handle, -8, owner)
                Dim errorCode = Marshal.GetLastPInvokeError()
                If previous = IntPtr.Zero AndAlso errorCode <> 0 Then Throw New ComponentModel.Win32Exception(errorCode)
            End If
            RunOneFrame()
            Dim renderHandle = WindowsComposition.ResolveHwnd(Me)
            If renderHandle <> IntPtr.Zero Then ShowWindow(renderHandle, 0)
            ShowFrame()
            Using timer As New Forms.Timer With {.Interval = 16}
                AddHandler timer.Tick, AddressOf FrameTick
                timer.Start()
                Forms.Application.Run(windowSurface)
            End Using
            If failure IsNot Nothing Then Throw New InvalidOperationException("The Project-Z shader editor stopped rendering.", failure)
        End Sub

        Protected Overrides Sub LoadContent()
            sprite = New SpriteBatch(GraphicsDevice)
            Dim resources As New ContentContainer(Content, GraphicsDevice)
            resources.LoadVectorFontsOnly()
            Services.AddService(GetType(SpriteBatch), sprite)
            Services.AddService(GetType(GraphicsDevice), GraphicsDevice)
            Services.AddService(GetType(ContentContainer), resources)
            manager = New SceneManager(Me, 60) With {.AutoResizeViewport = False, .UseWindowMessagesInput = True, .NativeInputWindow = windowSurface.Handle}
            manager.DesktopBackdrop.NativeWindowHandle = windowSurface.Handle
            scene = New ShaderEditorScene(manager, windowSurface, documentPath, graphJson, publish,
                Sub() windowSurface.WindowState = Forms.FormWindowState.Minimized,
                Sub() windowSurface.WindowState = If(windowSurface.WindowState = Forms.FormWindowState.Maximized, Forms.FormWindowState.Normal, Forms.FormWindowState.Maximized),
                AddressOf QueueWindowClose, takeReceipt, hosted, surface, openPresets)
            scene.Quality.AntiAliasingSamples = 4
            scene.Quality.PpiPerfectText = True
            manager.AddScene("shader-editor", scene)
            manager.ActiveScene = scene
            scene.Arrange(graphics.PreferredBackBufferWidth, graphics.PreferredBackBufferHeight)
            RefreshAppearance()
        End Sub

        Private Sub FrameTick(sender As Object, args As EventArgs)
            ' Do not add another timer interval after presentation or let
            ' modal window messages start a second frame on the same device.
            If inFrame OrElse closing Then Return
            inFrame = True
            Try
                If shouldClose() Then QueueWindowClose()
                If closing Then Return
                If windowSurface.WindowState = Forms.FormWindowState.Minimized Then Return
                RefreshAppearance()
                ResizeFrame()
                Tick()
                ShowFrame()
                backdrop?.Tick()
            Catch ex As Exception
                failure = ex
                QueueWindowClose()
            Finally
                inFrame = False
            End Try
        End Sub

        Private Sub WindowClosing(sender As Object, e As Forms.FormClosingEventArgs)
            If closing Then Return
            Select Case e.CloseReason
                Case Forms.CloseReason.WindowsShutDown, Forms.CloseReason.ApplicationExitCall,
                    Forms.CloseReason.FormOwnerClosing, Forms.CloseReason.TaskManagerClosing
                    closing = True
                    Return
            End Select
            e.Cancel = True
            If closeRequestPosted Then Return
            closeRequestPosted = True
            ' Process the native X on the form's message queue. Closing must not depend
            ' on the render timer running or on another preview frame completing.
            windowSurface.BeginInvoke(New Action(AddressOf RequestWindowClose))
        End Sub

        Private Sub RequestWindowClose()
            closeRequestPosted = False
            If closing Then Return
            If scene Is Nothing Then
                QueueWindowClose()
                Return
            End If
            scene.RequestClose()
            If Not closing AndAlso windowSurface.WindowState = Forms.FormWindowState.Minimized Then
                windowSurface.WindowState = Forms.FormWindowState.Normal
            End If
        End Sub

        Private Sub QueueWindowClose()
            If closing Then Return
            closing = True
            If Not windowSurface.IsHandleCreated OrElse windowSurface.IsDisposed Then Return
            windowSurface.BeginInvoke(New Action(
                Sub()
                    If Not windowSurface.IsDisposed Then windowSurface.Close()
                End Sub))
        End Sub

        Private Sub ResizeFrame()
            Dim size = windowSurface.ClientSize
            If size.Width = graphics.PreferredBackBufferWidth AndAlso size.Height = graphics.PreferredBackBufferHeight Then Return
            graphics.PreferredBackBufferWidth = size.Width
            graphics.PreferredBackBufferHeight = size.Height
            graphics.ApplyChanges()
            scene.Arrange(size.Width, size.Height)
        End Sub

        Private Sub RefreshAppearance()
            Dim source = getAppearance()
            If source Is appliedTheme Then Return
            appliedTheme = source
            Dim settings = ShaderEditorChrome.CreateAppearance(source)
            scene.ApplyAppearance(settings)
            If settings.DwmBlurEnabled Then
                Dim tint = New Color(CInt(settings.BackgroundColor.R), CInt(settings.BackgroundColor.G), CInt(settings.BackgroundColor.B), 110)
                If backdrop Is Nothing Then
                    backdrop = New DwmBackdropHost(windowSurface.Handle, tint)
                Else
                    backdrop.SetMaterial(True, tint)
                End If
            Else
                backdrop?.Dispose()
                backdrop = Nothing
            End If
        End Sub

        Protected Overrides Sub Update(gameTime As GameTime)
            manager.Tick(gameTime)
            scene.UpdateEditor()
            MyBase.Update(gameTime)
        End Sub

        Protected Overrides Function BeginDraw() As Boolean
            Return (scene.RenderRevision <> revision OrElse Stopwatch.GetTimestamp() >= nextIdleFrame) AndAlso MyBase.BeginDraw()
        End Function

        Protected Overrides Sub Draw(gameTime As GameTime)
            Dim size = GraphicsDevice.PresentationParameters
            If frame Is Nothing OrElse frame.Width <> size.BackBufferWidth OrElse frame.Height <> size.BackBufferHeight Then
                frame?.Dispose()
                frame = New RenderTarget2D(GraphicsDevice, size.BackBufferWidth, size.BackBufferHeight, False, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents)
                pixels = New Color(frame.Width * frame.Height - 1) {}
            End If
            GraphicsDevice.SetRenderTarget(frame)
            Try
                manager.Draw(gameTime)
            Finally
                GraphicsDevice.SetRenderTarget(Nothing)
            End Try
            revision = scene.RenderRevision
            nextIdleFrame = Stopwatch.GetTimestamp() + Stopwatch.Frequency \ 5
            frameReady = True
        End Sub

        Private Sub ShowFrame()
            If Not frameReady Then Return
            frameReady = False
            frame.GetData(pixels)
            windowSurface.Present(pixels, frame.Width, frame.Height)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                Dim compilerShutdown = If(scene Is Nothing, Task.CompletedTask, scene.CancelCompilationAsync())
                windowSurface.Dispose()
                manager?.Dispose()
                backdrop?.Dispose()
                frame?.Dispose()
                sprite?.Dispose()
                ' Allow the cancelled compiler to terminate its child process after the editor
                ' has left the message loop and released its visible window.
                Try
                    compilerShutdown.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult()
                Catch ex As TimeoutException
                End Try
            End If
            MyBase.Dispose(disposing)
        End Sub

        <DllImport("user32.dll", EntryPoint:="SetWindowLongPtrW", SetLastError:=True)>
        Private Shared Function SetWindowLongPtr(handle As IntPtr, index As Integer, value As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Private Shared Function ShowWindow(hwnd As IntPtr, command As Integer) As Boolean
        End Function
    End Class
End Namespace

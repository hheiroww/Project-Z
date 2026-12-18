Imports Microsoft.Xna.Framework
Imports Microsoft.Xna.Framework.Graphics
Imports System.Diagnostics
Imports System.Threading.Tasks

Namespace [Shared].Composition
    ''' <summary>Local desktop capture and cached GPU Gaussian material. No screen pixels are saved or transmitted.</summary>
    Public NotInheritable Class DesktopBackdrop
        Implements IDisposable
        Private ReadOnly game As Game
        Public ReadOnly Property Settings As New DesktopBackdropSettings()
        ''' <summary>Set before enabling, for a compositor-specific source or application integration.</summary>
        Public Property CaptureSourceFactory As Func(Of IDesktopCaptureSource)
        Public Property NativeWindowHandle As IntPtr
        ''' <summary>On Windows, optionally track a separate owner HWND for position and size while excluding NativeWindowHandle from capture.</summary>
        Public Property GeometryWindowHandle As IntPtr
        ''' <summary>Show the framework setup prompt when dependencies or capture permission are missing.</summary>
        Public Property ShowSetupPrompt As Boolean = True
        Public ReadOnly Property State As DesktopBackdropState = DesktopBackdropState.Disabled
        Public ReadOnly Property StatusMessage As String = String.Empty
        Public ReadOnly Property CapturedFrameCount As Long
        Public ReadOnly Property LastCaptureMilliseconds As Double
        ''' <summary>Changes when desktop pixels, host geometry or material settings need presentation.
        ''' Hosts that throttle idle drawing should compare this after SceneManager.Tick.</summary>
        Public ReadOnly Property RenderRevision As Long
            Get
                Return Threading.Interlocked.Read(renderRevisionValue)
            End Get
        End Property
        Public Event Unavailable(state As DesktopBackdropState, message As String)
        Private source As IDesktopCaptureSource
        Private captureTask As Task(Of Boolean)
        Private captureArea, frameArea, windowArea As Rectangle
        Private requestedWindow As Rectangle
        Private captureScale As Integer = 2
        Private frameScale As Integer = 2
        Private dpi As Single = 1
        Private requestedDpi, requestedRadius As Single
        Private renderRevisionValue As Long = 1
        Private observedSettings As (Enabled As Boolean, Radius As Single, Saturation As Single, Noise As Single, Tint As Color, Fallback As Color)
        Private rgba As Byte()
        Private readyPixels As Byte()
        Private readyArea As Rectangle
        Private readyScale As Integer
        Private readyFrame As Boolean
        Private nextCaptureAt As Long
        Private stopped As Boolean
        Private failed As Boolean
        Private disposed As Boolean
        Private openingTask As Task(Of IDesktopCaptureSource)
        Private retiringOpen As Task
        Private openingWindows As (Owner As IntPtr, Geometry As IntPtr)
        Private lastRequest As DesktopBackdropRequests.Request
        Private input As Texture2D
        Private scratch, blurred As RenderTarget2D
        Private ReadOnly prefilterTargets As New List(Of RenderTarget2D)()
        Private shader As Effect
        Private batch As SpriteBatch
        Private white As Texture2D
        Private dirty As Boolean
        Private renderedRadius As Single = -1
        Private Sub Invalidate()
            Threading.Interlocked.Increment(renderRevisionValue)
        End Sub
        Friend Sub New(game As Game)
            Me.game = game
        End Sub
        Public Sub Retry()
            ReleaseCapture()
            failed = False
            _StatusMessage = String.Empty
            Invalidate()
        End Sub
        Public Function RequestCapturePermission() As Boolean
            If Not OperatingSystem.IsMacOS() Then Return False
            Dim library = Runtime.InteropServices.NativeLibrary.Load("libProjectZDesktopCapture.dylib", GetType(DesktopBackdrop).Assembly, Nothing)
            Try
                Dim request = Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(Of RequestPermissionDelegate)(Runtime.InteropServices.NativeLibrary.GetExport(library, "pz_capture_request_permission"))
                Return request() <> 0
            Finally
                Runtime.InteropServices.NativeLibrary.Free(library)
            End Try
        End Function
        <Runtime.InteropServices.UnmanagedFunctionPointer(Runtime.InteropServices.CallingConvention.Cdecl)>
        Private Delegate Function RequestPermissionDelegate() As Integer
        Friend Sub Update()
            If disposed Then Return
            If NativeWindowHandle = IntPtr.Zero AndAlso CaptureSourceFactory Is Nothing Then
                Try
                    NativeWindowHandle = DesktopNativeWindow.Resolve(game)
                Catch ex As Exception
                    If Settings.Enabled Then Fail(DesktopBackdropState.Unsupported, ex.Message)
                End Try
            End If
            Dim requested As DesktopBackdropRequests.Request = Nothing
            If DesktopBackdropRequests.TryGet(NativeWindowHandle, requested) AndAlso requested IsNot lastRequest Then
                Settings.Enabled = requested.Enabled
                Settings.Tint = requested.Tint
                lastRequest = requested
            End If
            Dim material = (Settings.Enabled, Settings.BlurRadius, Settings.Saturation, Settings.NoiseOpacity, Settings.Tint, Settings.FallbackColor)
            If Not material.Equals(observedSettings) Then
                observedSettings = material
                Invalidate()
            End If
            If Not Settings.Enabled Then
                If Not stopped Then ReleaseCapture()
                failed = False : stopped = True : _State = DesktopBackdropState.Disabled
                Return
            End If
            stopped = False
            If failed Then Return
            Try
                If source Is Nothing Then
                    Dim windows = (NativeWindowHandle, GeometryWindowHandle)
                    If openingTask IsNot Nothing AndAlso Not openingWindows.Equals(windows) Then RetireOpening()
                    If retiringOpen IsNot Nothing Then
                        If Not retiringOpen.IsCompleted Then Return
                        retiringOpen = Nothing
                    End If
                    If openingTask IsNot Nothing Then
                        If Not openingTask.IsCompleted Then Return
                        Dim completed = openingTask
                        openingTask = Nothing
                        source = completed.GetAwaiter().GetResult()
                    ElseIf CaptureSourceFactory IsNot Nothing Then
                        source = CaptureSourceFactory.Invoke()
                    ElseIf OperatingSystem.IsWindows() Then
                        Dim owner = NativeWindowHandle, geometry = GeometryWindowHandle
                        If owner = IntPtr.Zero Then Return
                        BeginOpening(Function() DesktopCaptureFactory.Create(owner, geometry))
                        Return
                    Else
                        source = DesktopCaptureFactory.Create(NativeWindowHandle, GeometryWindowHandle)
                    End If
                    If source Is Nothing OrElse Not source.ExcludesHostWindow Then Throw New DesktopCaptureUnavailableException(DesktopBackdropState.Unsupported, "The capture provider must exclude the host window without returning a black placeholder.")
                    _State = DesktopBackdropState.Starting
                End If
                Dim bounds = source.WindowBounds
                Dim scaleDpi = Math.Clamp(source.DpiScale, 0.5F, 4)
                If bounds <> windowArea OrElse scaleDpi <> dpi Then
                    windowArea = bounds : dpi = scaleDpi
                    Invalidate()
                End If
                If captureTask IsNot Nothing Then
                    If Not captureTask.IsCompleted Then Return
                    Dim available = captureTask.GetAwaiter().GetResult()
                    captureTask = Nothing
                    If available Then
                        ' Keep one ready frame separate from the worker buffer. A
                        ' newer capture can replace pixels that were never drawn.
                        Dim spare = readyPixels
                        readyPixels = rgba
                        rgba = spare
                        readyArea = captureArea
                        readyScale = captureScale
                        readyFrame = True
                        _CapturedFrameCount += 1
                        _State = DesktopBackdropState.Active
                        Invalidate()
                    End If
                End If
                Dim geometryChanged = windowArea <> requestedWindow OrElse dpi <> requestedDpi OrElse Settings.BlurRadius <> requestedRadius
                Dim now = Stopwatch.GetTimestamp()
                If windowArea.Width <= 0 OrElse windowArea.Height <= 0 OrElse
                    (Not geometryChanged AndAlso now < nextCaptureAt) Then Return
                Dim padding = CInt(Math.Ceiling(Math.Clamp(Settings.BlurRadius, 0, 100) * dpi * 3)) + 4
                Dim required = windowArea
                required.Inflate(padding, padding)
                If Not captureArea.Contains(required) OrElse captureArea.Width > required.Width + 512 OrElse captureArea.Height > required.Height + 512 Then
                    ' Overscan keeps the desktop anchored during an outstanding read.
                    ' Quantized dimensions reuse CPU/GPU buffers through small resizes.
                    captureArea = required
                    captureArea.Inflate(64, 64)
                    captureArea.Width = ((captureArea.Width + 127) \ 128) * 128
                    captureArea.Height = ((captureArea.Height + 127) \ 128) * 128
                End If
                captureScale = If(Settings.BlurRadius >= 10, 2, 1)
                While (CLng(captureArea.Width) * captureArea.Height \ (captureScale * captureScale) > 8L * 1024 * 1024 OrElse
                       captureArea.Width \ captureScale > 8192 OrElse captureArea.Height \ captureScale > 8192) AndAlso captureScale < 8
                    captureScale *= 2
                End While
                Dim length = CInt(CLng((captureArea.Width + captureScale - 1) \ captureScale) * ((captureArea.Height + captureScale - 1) \ captureScale) * 4)
                If rgba Is Nothing OrElse rgba.Length <> length Then ReDim rgba(length - 1)
                requestedWindow = windowArea : requestedDpi = dpi : requestedRadius = Settings.BlurRadius
                Dim interval = Stopwatch.Frequency \ Math.Clamp(Settings.CaptureFramesPerSecond, 1, 60)
                ' TickCount64 can advance in 15 or 16 ms steps on Windows. Use the
                ' monotonic high-resolution clock and keep the phase through small
                ' render-loop delays. Rebase after a missed interval or a move.
                nextCaptureAt = If(geometryChanged OrElse nextCaptureAt = 0 OrElse now - nextCaptureAt >= interval,
                    now + interval, nextCaptureAt + interval)
                BeginCapture(source, captureArea, captureScale, rgba)
            Catch ex As DesktopCaptureUnavailableException
                Fail(ex.State, ex.Message)
            Catch ex As Exception
                Fail(DesktopBackdropState.Failed, ex.Message)
            End Try
        End Sub
        ' Allocate the worker closure only when a capture is actually due.
        Private Sub BeginCapture(current As IDesktopCaptureSource, area As Rectangle, scale As Integer, buffer As Byte())
            captureTask = Task.Run(Function()
                                       Dim started = Stopwatch.GetTimestamp()
                                       Try
                                           Return current.TryCapture(area, scale, buffer)
                                       Finally
                                           _LastCaptureMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds
                                       End Try
                                   End Function)
        End Sub
        Private Sub Fail(state As DesktopBackdropState, message As String)
            ReleaseCapture()
            failed = True
            _State = state : _StatusMessage = message
            Invalidate()
            RaiseEvent Unavailable(state, message)
        End Sub
        Private Sub BeginOpening(create As Func(Of IDesktopCaptureSource))
            ' Windows capture creates a separate D3D11 device and can wait on the driver.
            ' A dedicated worker keeps that wait off the UI and out of the shared pool.
            openingWindows = (NativeWindowHandle, GeometryWindowHandle)
            openingTask = Task.Factory.StartNew(create, Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
            _State = DesktopBackdropState.Starting
        End Sub

        Private Sub RetireOpening()
            If openingTask Is Nothing Then Return
            retiringOpen = openingTask.ContinueWith(Sub(completed)
                                                        If completed.IsCompletedSuccessfully Then
                                                            completed.Result?.Dispose()
                                                        Else
                                                            Dim ignored = completed.Exception
                                                        End If
                                                    End Sub, TaskScheduler.Default)
            openingTask = Nothing
        End Sub

        Private Sub ReleaseCapture()
            RetireOpening()
            Dim previous = source
            source = Nothing
            If previous IsNot Nothing Then
                If captureTask IsNot Nothing AndAlso Not captureTask.IsCompleted Then
                    captureTask.ContinueWith(Sub(completed)
                                                 Dim ignored = completed.Exception
                                                 previous.Dispose()
                                             End Sub, TaskScheduler.Default)
                Else
                    If captureTask IsNot Nothing Then
                        Dim ignored = captureTask.Exception
                    End If
                    previous.Dispose()
                End If
            End If
            captureTask = Nothing
            ' A released source can still be finishing on its worker. A retry must
            ' get a separate buffer rather than race that source for the same pixels.
            rgba = Nothing
            readyPixels = Nothing
            readyFrame = False
            frameArea = Rectangle.Empty
            captureArea = Rectangle.Empty : requestedWindow = Rectangle.Empty
            nextCaptureAt = 0
            _State = DesktopBackdropState.Starting
        End Sub
        Private Sub UploadCapturedFrame(device As GraphicsDevice)
            If Not readyFrame Then Return
            Try
                Dim width = (readyArea.Width + readyScale - 1) \ readyScale
                Dim height = (readyArea.Height + readyScale - 1) \ readyScale
                If input Is Nothing OrElse input.Width <> width OrElse input.Height <> height Then
                    input?.Dispose()
                    input = New Texture2D(device, width, height)
                End If
                ' Copy and submit the texture only when drawing the backdrop,
                ' after the scene has processed the pending input.
                input.SetData(readyPixels)
                frameArea = readyArea
                frameScale = readyScale
                dirty = True
                readyFrame = False
                If rgba Is Nothing Then
                    rgba = readyPixels
                    readyPixels = Nothing
                End If
            Catch ex As Exception
                Fail(DesktopBackdropState.Failed, ex.Message)
            End Try
        End Sub
        Friend Function Draw(device As GraphicsDevice, overlay As Color) As Boolean
            ' Sample geometry and upload completed work at the last possible moment,
            ' including hosts that update and present on different schedules.
            Update()
            If Not Settings.Enabled OrElse disposed Then Return False
            UploadCapturedFrame(device)
            If batch Is Nothing Then
                batch = New SpriteBatch(device)
                white = New Texture2D(device, 1, 1)
                white.SetData({Color.White})
            End If
            Dim targets As RenderTargetBinding() = Nothing
            Dim viewport = device.Viewport
            Dim scissor = device.ScissorRectangle
            Dim rasterizer = device.RasterizerState
            Dim blend = device.BlendState
            Dim depth = device.DepthStencilState
            Try
                Dim valid = input IsNot Nothing AndAlso frameArea.Width > 0 AndAlso frameArea.Height > 0 AndAlso windowArea.Width > 0 AndAlso windowArea.Height > 0
                If valid Then
                    If shader Is Nothing Then
                        Using stream = GetType(DesktopBackdrop).Assembly.GetManifestResourceStream("ProjectZ.Resources.DesktopBlur.mgfx")
                            Using bytes As New IO.MemoryStream()
                                stream.CopyTo(bytes)
                                shader = New Effect(device, bytes.ToArray())
                            End Using
                        End Using
                    End If
                    Dim radius = Math.Clamp(Settings.BlurRadius, 0, 100) * dpi
                    ' Paired bilinear taps represent adjacent Gaussian texels.
                    ' Scaling their spacing above one texel creates gaps and visible
                    ' bands, so match the working resolution to the requested sigma.
                    Dim workingScale = Math.Max(frameScale, radius / 2.94F)
                    Dim width = Math.Max(1, CInt(Math.Floor(frameArea.Width / workingScale)))
                    Dim height = Math.Max(1, CInt(Math.Floor(frameArea.Height / workingScale)))
                    If radius > 0 AndAlso (blurred Is Nothing OrElse blurred.Width <> width OrElse blurred.Height <> height) Then
                        scratch?.Dispose() : blurred?.Dispose()
                        scratch = New RenderTarget2D(device, width, height, False, SurfaceFormat.Color, DepthFormat.None)
                        blurred = New RenderTarget2D(device, width, height, False, SurfaceFormat.Color, DepthFormat.None)
                        dirty = True
                    End If
                    If radius > 0 AndAlso (dirty OrElse radius <> renderedRadius) Then
                        targets = device.GetRenderTargets()
                        Dim filtered = Prefilter(device, width, height)
                        shader.CurrentTechnique = shader.Techniques("Gaussian")
                        Pass(device, filtered, scratch, New Vector2(radius / 2.94F / frameArea.Width, 0))
                        Pass(device, scratch, blurred, New Vector2(0, radius / 2.94F / frameArea.Height))
                        dirty = False : renderedRadius = radius
                        RestoreTarget(device, targets)
                        targets = Nothing
                        device.Viewport = viewport
                    End If
                    shader.CurrentTechnique = shader.Techniques("Material")
                    shader.Parameters("Saturation").SetValue(Math.Clamp(Settings.Saturation, 0, 2))
                    shader.Parameters("NoiseOpacity").SetValue(Math.Clamp(Settings.NoiseOpacity, 0, 0.1F))
                    shader.Parameters("MaterialTint").SetValue(Settings.Tint.ToVector4())
                    shader.Parameters("ScreenOrigin").SetValue(New Vector2(frameArea.X, frameArea.Y))
                    shader.Parameters("DesktopExtent").SetValue(New Vector2(frameArea.Width, frameArea.Height))
                    ' Keep the blurred image anchored in desktop pixels. Rounding
                    ' to the reduced texture's texels makes the image jump while dragging.
                    shader.Parameters("ViewportUv").SetValue(New Vector4(
                        (windowArea.X - frameArea.X) / CSng(frameArea.Width), (windowArea.Y - frameArea.Y) / CSng(frameArea.Height),
                        windowArea.Width / CSng(frameArea.Width), windowArea.Height / CSng(frameArea.Height)))
                    batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, shader)
                    ' Zero blur still applies tint, saturation and noise, but
                    ' needs neither Gaussian pass nor the intermediate targets.
                    batch.Draw(If(radius > 0, blurred, input), viewport.Bounds, Color.White)
                    batch.End()
                Else
                    batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque)
                    batch.Draw(white, viewport.Bounds, New Color(Settings.FallbackColor.R, Settings.FallbackColor.G, Settings.FallbackColor.B, CByte(255)))
                    batch.End()
                End If
                If overlay.A > 0 Then
                    batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend)
                    batch.Draw(white, viewport.Bounds, overlay)
                    batch.End()
                End If
                Return True
            Finally
                If targets IsNot Nothing Then RestoreTarget(device, targets)
                device.Viewport = viewport : device.ScissorRectangle = scissor
                device.RasterizerState = rasterizer : device.BlendState = blend : device.DepthStencilState = depth
            End Try
        End Function
        Private Shared Sub RestoreTarget(device As GraphicsDevice, targets As RenderTargetBinding())
            If targets.Length = 0 Then device.SetRenderTarget(Nothing) Else device.SetRenderTargets(targets)
        End Sub
        Private Function Prefilter(device As GraphicsDevice, targetWidth As Integer, targetHeight As Integer) As Texture2D
            Dim current As Texture2D = input
            Dim index = 0
            ' Reduce by at most two per pass so fine desktop details are averaged
            ' before decimation instead of aliasing into the broad blur material.
            ' Use the last stage directly at the Gaussian resolution. A matching
            ' capture texture needs no prefilter copy.
            While current.Width <> targetWidth OrElse current.Height <> targetHeight
                Dim width = Math.Max(targetWidth, (current.Width + 1) \ 2)
                Dim height = Math.Max(targetHeight, (current.Height + 1) \ 2)
                If index = prefilterTargets.Count Then
                    prefilterTargets.Add(New RenderTarget2D(device, width, height, False, SurfaceFormat.Color, DepthFormat.None))
                ElseIf prefilterTargets(index).Width <> width OrElse prefilterTargets(index).Height <> height Then
                    prefilterTargets(index).Dispose()
                    prefilterTargets(index) = New RenderTarget2D(device, width, height, False, SurfaceFormat.Color, DepthFormat.None)
                End If
                Dim target = prefilterTargets(index)
                device.SetRenderTarget(target)
                batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone)
                batch.Draw(current, target.Bounds, Color.White)
                batch.End()
                current = target : index += 1
            End While
            While prefilterTargets.Count > index
                prefilterTargets(prefilterTargets.Count - 1).Dispose()
                prefilterTargets.RemoveAt(prefilterTargets.Count - 1)
            End While
            Return current
        End Function
        Private Sub Pass(device As GraphicsDevice, sourceTexture As Texture2D, target As RenderTarget2D, direction As Vector2)
            device.SetRenderTarget(target)
            shader.Parameters("BlurStep").SetValue(direction)
            batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, shader)
            batch.Draw(sourceTexture, target.Bounds, Color.White)
            batch.End()
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            If disposed Then Return
            disposed = True
            ReleaseCapture()
            _State = DesktopBackdropState.Disabled
            DesktopBackdropRequests.Remove(NativeWindowHandle)
            input?.Dispose() : scratch?.Dispose() : blurred?.Dispose()
            For Each target In prefilterTargets
                target.Dispose()
            Next
            prefilterTargets.Clear()
            white?.Dispose() : shader?.Dispose() : batch?.Dispose()
        End Sub
    End Class
End Namespace

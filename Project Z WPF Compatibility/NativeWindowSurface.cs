using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input.Touch;
using ProjectZ.Shared.Content;
using ProjectZ.Shared.Drawing;
using ProjectZ.Windows.Composition;

namespace ProjectZ.WpfCompatibility;

/// <summary>A native HWND, graphics device and scene owned by one desktop window.</summary>
public sealed class NativeWindowSurface : IDisposable
{
    readonly SurfaceGame game;
    readonly IntPtr rendererHandle;
    LayeredPresentationWindow? layeredWindow;
    bool disposed;
    public Scene Scene { get { VerifyAlive(); return game.SurfaceScene; } }
    public IntPtr Handle { get { VerifyAlive(); return layeredWindow?.Handle ?? rendererHandle; } }
    internal static IntPtr ResolvePresentationHandle(Game game) =>
        game is SurfaceGame { LayeredHandle: var handle } && handle != IntPtr.Zero
            ? handle
            : WindowsComposition.ResolveHwnd(game);
    public int FrameCount { get { VerifyAlive(); return game.FrameCount; } }
    public bool IsClosed => disposed || game.Closed || !IsWindow(layeredWindow?.Handle ?? rendererHandle);
    public string Title
    {
        get { VerifyAlive(); return game.Window.Title; }
        set
        {
            VerifyAlive();
            game.Window.Title = value;
            if (layeredWindow != null) SetWindowText(layeredWindow.Handle, value);
        }
    }
    public NativeWindowSurface(string title, int width, int height) : this(title, width, height, deferPresentation: false) { }
    internal NativeWindowSurface(string title, int width, int height, bool deferPresentation)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Threading.Dispatcher.CurrentDispatcher.VerifyAccess();
        game = new(title + " " + Guid.NewGuid().ToString("N"), width, height, deferPresentation);
        try { game.RunOneFrame(); }
        catch { game.Dispose(); throw; }
        rendererHandle = global::ProjectZ.Windows.Composition.WindowsComposition.ResolveHwnd(game);
        if (!IsWindow(rendererHandle)) { game.Dispose(); throw new InvalidOperationException("The renderer did not create a native window."); }
        if (deferPresentation) ShowWindow(rendererHandle, 0);
        game.Window.Title = title;
    }
    public void RenderFrame() { VerifyAlive(); game.RenderTick(true); }
    internal void RenderFrame(bool force) { VerifyAlive(); game.RenderTick(force); }
    internal void SetDesktopBackdrop(bool enabled, int captureFramesPerSecond)
    {
        VerifyAlive();
        game.SetDesktopBackdrop(Handle, enabled, captureFramesPerSecond);
    }
    public void Resize(int width, int height)
    {
        VerifyAlive();
        game.Resize(width, height);
        if (layeredWindow == null || width <= 0 || height <= 0) return;
        DesktopNative.SetWindowPos(layeredWindow.Handle, IntPtr.Zero, 0, 0, width, height, 0x0002 | 0x0004 | 0x0010);
        ShowWindow(rendererHandle, 0);
    }
    public void DispatchClick(int x, int y) { VerifyAlive(); game.DispatchClick(x, y); }
    public void DispatchRightClick(int x, int y) { VerifyAlive(); game.DispatchRightClick(x, y); }
    public void DispatchTextInput(string text) { VerifyAlive(); game.DispatchTextInput(text); }
    public void DispatchKey(Microsoft.Xna.Framework.Input.Keys key) { VerifyAlive(); game.DispatchKey(key); }
    public void SetOwner(NativeWindowSurface? owner)
    {
        VerifyAlive();
        if (ReferenceEquals(owner, this)) throw new ArgumentException("A window cannot own itself.", nameof(owner));
        var handle = owner?.Handle ?? IntPtr.Zero;
        SetOwner(handle);
    }
    public void SetOwner(IntPtr handle)
    {
        VerifyAlive(); Marshal.SetLastPInvokeError(0);
        if (SetWindowLongPtr(Handle, -8, handle) == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    public void SetVisible(bool visible)
    {
        VerifyAlive();
        if (visible)
        {
            game.StartWindowPresentation();
            if (layeredWindow != null) game.RenderTick(true);
        }
        ShowWindow(Handle, visible ? 4 : 0);
    }
    internal void EnableLayeredPresentation(double opacity)
    {
        VerifyAlive();
        if (layeredWindow != null) return;
        // The renderer's DXGI flip-model swap chain and UpdateLayeredWindow must
        // target different HWNDs. Only this layered window appears on the desktop.
        var owner = DesktopNative.GetWindowLongPtr(rendererHandle, -8);
        layeredWindow = new LayeredPresentationWindow(game.Window.Title);
        try
        {
            if (owner != IntPtr.Zero) SetOwner(owner);
            game.EnableLayeredPresentation(layeredWindow.Handle, opacity);
        }
        catch
        {
            layeredWindow.Dispose();
            layeredWindow = null;
            throw;
        }
    }
    internal void SetLayeredOpacity(double opacity) { VerifyAlive(); game.SetLayeredOpacity(opacity); }
    public Color[] CaptureFrame()
    {
        VerifyAlive(); return game.CaptureFrame();
    }
    public void SaveFrame(string path) { VerifyAlive(); game.SaveFrame(path); }
    void VerifyAlive() { ObjectDisposedException.ThrowIf(disposed, this); Threading.Dispatcher.CurrentDispatcher.VerifyAccess(); }
    public void Dispose()
    {
        if (disposed) return; Threading.Dispatcher.CurrentDispatcher.VerifyAccess();
        disposed = true;
        try { game.Dispose(); }
        finally { layeredWindow?.Dispose(); }
    }
    sealed class LayeredPresentationWindow : System.Windows.Forms.NativeWindow, IDisposable
    {
        public LayeredPresentationWindow(string title) => CreateHandle(new()
        {
            Caption = title,
            Style = unchecked((int)0x80000000), // WS_POPUP
            ExStyle = 0x00080000, // WS_EX_LAYERED
            Width = 1,
            Height = 1
        });

        public void Dispose() => DestroyHandle();
    }
    sealed class SurfaceScene(SceneManager manager) : Scene(manager);
    sealed class SurfaceGame : Game
    {
        static readonly FieldInfo? legacyTouchWindow = typeof(TouchPanel).GetField("PrimaryWindow", BindingFlags.Static | BindingFlags.NonPublic);
        readonly GraphicsDeviceManager graphics;
        SceneManager manager = null!;
        SpriteBatch presentation = null!;
        RenderTarget2D? frame;
        LayeredWindowFrame? layeredFrame;
        Color[]? layeredPixels;
        IntPtr layeredHandle;
        byte layeredOpacity = byte.MaxValue;
        bool windowPresentationStarted;
        readonly string? profilePath = Environment.GetEnvironmentVariable("PROJECTZ_FRAME_PROFILE");
        readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        double frameMilliseconds;
        double lastDrawMilliseconds;
        int profiledFrames;
        int profiledTicks;
        bool forceFrame;
        long renderedRevision;
        long renderedBackdropRevision;
        long nextIdleFrame;
        Color? backgroundBeforeBackdrop;
        public Scene SurfaceScene { get; private set; } = null!;
        public IntPtr LayeredHandle => layeredHandle;
        public int FrameCount { get; private set; }
        public bool Closed { get; private set; }
        public SurfaceGame(string title, int width, int height, bool deferPresentation)
        {
            Exiting += (_, _) => Closed = true;
            windowPresentationStarted = !deferPresentation;
            // The application host owns pacing. Each child game must not wait
            // for its own fixed clock or vertical retrace on the shared UI thread.
            IsFixedTimeStep = false;
            InactiveSleepTime = TimeSpan.Zero;
            graphics = new(this) { PreferredBackBufferWidth = width, PreferredBackBufferHeight = height, GraphicsProfile = GraphicsProfile.HiDef, SynchronizeWithVerticalRetrace = false };
            graphics.DeviceReset += BindTouchPanelForReset;
            Window.Title = title; Window.AllowUserResizing = true; IsMouseVisible = true; Content.RootDirectory = Application.Active?.StartupOptions.ContentRoot ?? "Content";
        }
        void BindTouchPanelForReset(object? sender, EventArgs args)
        {
            // MonoGame 3.8.5.1 clears its process-wide touch window when any
            // game closes. This manager event runs before MonoGame sizes the
            // touch panel, so attach the live window whose device just reset.
            if (legacyTouchWindow is { IsInitOnly: false } field && field.FieldType == typeof(GameWindow))
                field.SetValue(null, Window);
        }
        public void Resize(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (graphics.PreferredBackBufferWidth == width && graphics.PreferredBackBufferHeight == height) return;
            graphics.PreferredBackBufferWidth = width; graphics.PreferredBackBufferHeight = height; graphics.ApplyChanges();
            SurfaceScene?.RequestRender();
        }
        public void EnableLayeredPresentation(IntPtr handle, double opacity)
        {
            layeredHandle = handle;
            layeredFrame = new LayeredWindowFrame();
            manager.NativeInputWindow = handle;
            SurfaceScene.BackgroundColor = Color.Transparent;
            SetLayeredOpacity(opacity);
        }
        public void SetLayeredOpacity(double opacity)
        {
            var next = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * byte.MaxValue);
            if (layeredOpacity == next) return;
            layeredOpacity = next;
            layeredFrame?.SetOpacity(layeredHandle, next);
        }
        public void StartWindowPresentation()
        {
            if (windowPresentationStarted) return;
            windowPresentationStarted = true;
            SurfaceScene.RequestRender();
        }
        protected override void LoadContent()
        {
            var batch = new SpriteBatch(GraphicsDevice); var resources = new ContentContainer(Content, GraphicsDevice); resources.LoadVectorFontsOnly();
            presentation = new SpriteBatch(GraphicsDevice);
            Services.AddService(typeof(SpriteBatch), batch); Services.AddService(typeof(GraphicsDevice), GraphicsDevice); Services.AddService(typeof(ContentContainer), resources);
            manager = new(this); SurfaceScene = new SurfaceScene(manager) { EnableDesignTimeControls = false };
            SurfaceScene.Quality.AntiAliasingSamples = 4;
            SurfaceScene.Quality.Filtering = TextureFiltering.Anisotropic16x;
            SurfaceScene.EnableFrameProfiling = !string.IsNullOrWhiteSpace(profilePath);
            manager.UseWindowMessagesInput = true;
            if (Application.Active is {} app)
            {
                app.StartupOptions.Apply(manager);
                SurfaceScene.Quality.AntiAliasingSamples = app.StartupOptions.AntiAliasingSamples;
                SurfaceScene.Quality.Filtering = app.StartupOptions.TextureFiltering;
                TargetElapsedTime = TimeSpan.FromSeconds(1d / app.StartupOptions.FramesPerSecond);
                SurfaceScene.BackgroundColor = app.StartupOptions.BackgroundColor;
            }
            manager.AddScene("window", SurfaceScene); manager.ActiveScene = SurfaceScene;
        }
        protected override void Update(GameTime time)
        {
            if (!windowPresentationStarted) return;
            manager.Tick(time);
            base.Update(time);
        }
        public void SetDesktopBackdrop(IntPtr window, bool enabled, int captureFramesPerSecond)
        {
            var backdrop = manager.DesktopBackdrop;
            backdrop.NativeWindowHandle = window;
            backdrop.Settings.CaptureFramesPerSecond = captureFramesPerSecond;
            backdrop.Settings.Enabled = enabled;
            if (enabled)
            {
                backgroundBeforeBackdrop ??= SurfaceScene.BackgroundColor;
                SurfaceScene.BackgroundColor = Color.Transparent;
            }
            else if (backgroundBeforeBackdrop is { } background)
            {
                SurfaceScene.BackgroundColor = background;
                backgroundBeforeBackdrop = null;
            }
            SurfaceScene.RequestRender();
        }
        protected override bool BeginDraw()
        {
            // Keep ticking input and animation clocks, but reuse the presented
            // frame while imported UI is unchanged. Periodic refresh preserves
            // native carets and controls that draw from elapsed time.
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            bool backdropChanged = SurfaceScene.UseDesktopBackdrop && manager.DesktopBackdrop.Settings.Enabled &&
                manager.DesktopBackdrop.RenderRevision != renderedBackdropRevision;
            if (!forceFrame && !backdropChanged && FrameCount > 0 && SurfaceScene.RenderRevision == renderedRevision && now < nextIdleFrame) return false;
            return base.BeginDraw();
        }
        protected override void Draw(GameTime time)
        {
            var started = profilePath == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            var sceneRevision = SurfaceScene.RenderRevision;
            var backdropRevision = manager.DesktopBackdrop.RenderRevision;
            var size = GraphicsDevice.PresentationParameters;
            if (frame == null || frame.Width != size.BackBufferWidth || frame.Height != size.BackBufferHeight) { frame?.Dispose(); frame = new(GraphicsDevice, size.BackBufferWidth, size.BackBufferHeight, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents); }
            GraphicsDevice.SetRenderTarget(frame); SurfaceScene.Draw(time); GraphicsDevice.SetRenderTarget(null);
            if (windowPresentationStarted && layeredFrame == null)
            {
                presentation.Begin(SpriteSortMode.Immediate, BlendState.Opaque);
                presentation.Draw(frame, new Rectangle(0, 0, frame.Width, frame.Height), Color.White);
                presentation.End();
            }
            FrameCount++; base.Draw(time);
            // Draw can consume another capture or otherwise invalidate the scene.
            // Acknowledge only the revision this presentation started with.
            renderedRevision = sceneRevision;
            renderedBackdropRevision = backdropRevision;
            nextIdleFrame = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 4;
            if (started != 0) lastDrawMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        protected override void EndDraw()
        {
            // Wait for the window to choose its presentation target. Initialize the device
            // off-screen until the Window selects ordinary or per-pixel-alpha presentation.
            if (!windowPresentationStarted) return;
            if (layeredFrame == null) { base.EndDraw(); return; }
            if (frame == null) return;
            int pixelCount = frame.Width * frame.Height;
            if (layeredPixels?.Length != pixelCount) layeredPixels = new Color[pixelCount];
            frame.GetData(layeredPixels);
            // The swap chain belongs to the hidden renderer. Retire the native
            // frame so its per-frame descriptors can be reused. The separate
            // transparent window receives only the pixels we just read back.
            base.EndDraw();
            layeredFrame.Present(layeredHandle, layeredPixels, frame.Width, frame.Height, layeredOpacity);
        }
        public void RenderTick(bool force)
        {
            forceFrame = force;
            if (string.IsNullOrWhiteSpace(profilePath)) { Tick(); return; }
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            int framesBefore = FrameCount;
            Tick();
            {
                frameMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                profiledFrames += FrameCount - framesBefore;
                profiledTicks++;
                if (profileClock.ElapsedMilliseconds >= 5000)
                {
                    File.AppendAllText(profilePath!, System.Text.Json.JsonSerializer.Serialize(new { Window = Window.Title, Frames = profiledFrames, FPS = profiledFrames / profileClock.Elapsed.TotalSeconds, Ticks = profiledTicks, TickMs = frameMilliseconds / profiledTicks, DrawMs = lastDrawMilliseconds, LayoutMs = SurfaceScene.LastLayoutMilliseconds, RenderMs = SurfaceScene.LastRenderMilliseconds, ElementTickMs = SurfaceScene.LastElementTickMilliseconds, Elements = SurfaceScene.Elements.Count, Costs = SurfaceScene.ElementDrawProfile, Counts = SurfaceScene.ElementDrawCounts, AA = SurfaceScene.Quality.AntiAliasingSamples, AF = SurfaceScene.Quality.Filtering.ToString() }) + Environment.NewLine);
                    profileClock.Restart(); frameMilliseconds = 0; profiledFrames = 0; profiledTicks = 0;
                }
            }
        }
        public Color[] CaptureFrame() { if (frame == null) throw new InvalidOperationException("The window has not drawn a frame."); var pixels = new Color[frame.Width * frame.Height]; frame.GetData(pixels); return pixels; }
        public void SaveFrame(string path) { if (frame == null) throw new InvalidOperationException("The window has not drawn a frame."); using var file = File.Create(path); frame.SaveAsPng(file, frame.Width, frame.Height); }
        public void DispatchClick(int x, int y) { var previous = manager.UseExternalInput; manager.UseExternalInput = true; var viewport = GraphicsDevice.PresentationParameters; try { manager.InjectMouseLeftDown(x, y, viewport.BackBufferWidth, viewport.BackBufferHeight); manager.InjectMouseLeftUp(x, y, viewport.BackBufferWidth, viewport.BackBufferHeight); } finally { manager.UseExternalInput = previous; } }
        public void DispatchRightClick(int x, int y) { var previous = manager.UseExternalInput; manager.UseExternalInput = true; var viewport = GraphicsDevice.PresentationParameters; try { manager.InjectMouseRightDown(x, y, viewport.BackBufferWidth, viewport.BackBufferHeight); manager.InjectMouseRightUp(x, y, viewport.BackBufferWidth, viewport.BackBufferHeight); } finally { manager.UseExternalInput = previous; } }
        public void DispatchTextInput(string text) { var previous = manager.UseExternalInput; manager.UseExternalInput = true; try { manager.InjectTextInput(text); } finally { manager.UseExternalInput = previous; } }
        public void DispatchKey(Microsoft.Xna.Framework.Input.Keys key) { var previous = manager.UseExternalInput; manager.UseExternalInput = true; try { manager.InjectKeyDown(key); manager.InjectKeyUp(key); } finally { manager.UseExternalInput = previous; } }
        protected override void Dispose(bool disposing) { if (disposing) { manager?.Dispose(); frame?.Dispose(); presentation?.Dispose(); layeredFrame?.Dispose(); } base.Dispose(disposing); }
    }
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll", EntryPoint = "SetWindowTextW", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr handle, string text);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] static extern IntPtr SetWindowLongPtr(IntPtr handle, int index, IntPtr value);
}

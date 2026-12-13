using System.ComponentModel;
using System.Runtime.InteropServices;
using ProjectZ.Shared.Drawing;
using Native = ProjectZ.Shared.Drawing.UI.Input;

namespace ProjectZ.WpfCompatibility
{
    public enum WindowState { Normal, Minimized, Maximized }
    public enum WindowStyle { None, SingleBorderWindow, ThreeDBorderWindow, ToolWindow }
    public enum WindowStartupLocation { Manual, CenterScreen, CenterOwner }
    public enum ResizeMode { NoResize, CanMinimize, CanResize, CanResizeWithGrip }
    public enum SizeToContent { Manual, Width, Height, WidthAndHeight }
    public static class SystemParameters
    {
        static Rect Rect(System.Drawing.Rectangle r) => new(r.X,r.Y,r.Width,r.Height);
        public static Rect WorkArea => Rect(System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea);
        public static double PrimaryScreenWidth => System.Windows.Forms.Screen.PrimaryScreen!.Bounds.Width;
        public static double PrimaryScreenHeight => System.Windows.Forms.Screen.PrimaryScreen!.Bounds.Height;
        public static double VirtualScreenLeft => System.Windows.Forms.SystemInformation.VirtualScreen.Left;
        public static double VirtualScreenTop => System.Windows.Forms.SystemInformation.VirtualScreen.Top;
        public static double VirtualScreenWidth => System.Windows.Forms.SystemInformation.VirtualScreen.Width;
        public static double VirtualScreenHeight => System.Windows.Forms.SystemInformation.VirtualScreen.Height;
        public static bool ClientAreaAnimation => DesktopNative.SystemParametersInfo(0x1042,0,out var enabled,0) && enabled;
    }
    public static class SystemCommands
    {
        public static void MinimizeWindow(Window window) => window.WindowState=WindowState.Minimized;
        public static void MaximizeWindow(Window window) => window.WindowState=WindowState.Maximized;
        public static void RestoreWindow(Window window) => window.WindowState=WindowState.Normal;
        public static void CloseWindow(Window window) => window.Close();
    }
    public partial class Window
    {
        internal NativeWindowSurface? surface;
        readonly Scene? previousConstructionScene;
        bool rendering, pendingSurfaceDispose, nativeSizeMove;
        Interop.HwndSource? messageSource;
        IntPtr WindowMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if(message==0x10) { handled=true;Close(); }
            else if (message == 0x5) // WM_SIZE, including taskbar/system-menu state changes
            {
                var nativeState = wParam.ToInt32() == 1 ? WindowState.Minimized : wParam.ToInt32() == 2 ? WindowState.Maximized : WindowState.Normal;
                if (state != nativeState)
                {
                    if (state == WindowState.Normal && lastBounds is {} bounds) RestoreBounds = bounds;
                    state = nativeState;
                    StateChanged?.Invoke(this, EventArgs.Empty);
                    Changed(nameof(WindowState));
                }
                if (nativeSizeMove && nativeState != WindowState.Minimized) RenderNativeFrame();
            }
            else if (message == 0x231) nativeSizeMove = true; // WM_ENTERSIZEMOVE
            else if (message == 0x232) // WM_EXITSIZEMOVE
            {
                nativeSizeMove = false;
                nextNativeFrame = 0;
                RenderNativeFrame();
            }
            else if (message == 0x83 && HasCustomFrame) // WM_NCCALCSIZE
            {
                // Retain the resize style for Windows sizing/snap behavior, but
                // allocate the entire window to the application's own UI.
                handled = true;
            }
            else if (message == 0x84 && HasCustomFrame && !DesktopNative.IsZoomed(hwnd) && resize is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
            {
                var bounds = ReadBounds();
                int x = unchecked((short)lParam.ToInt64()), y = unchecked((short)(lParam.ToInt64() >> 16));
                var edges = Shell.WindowChrome.GetWindowChrome(this)?.ResizeBorderThickness ?? new Thickness(8);
                bool leftEdge = x < bounds.Left + edges.Left, rightEdge = x >= bounds.Right - edges.Right;
                bool topEdge = y < bounds.Top + edges.Top, bottomEdge = y >= bounds.Bottom - edges.Bottom;
                int hit = topEdge ? (leftEdge ? 13 : rightEdge ? 14 : 12) : bottomEdge ? (leftEdge ? 16 : rightEdge ? 17 : 15) : leftEdge ? 10 : rightEdge ? 11 : 0;
                if (hit != 0) { handled = true; return new IntPtr(hit); }
            }
            else if (message == 0x24) // WM_GETMINMAXINFO
            {
                var sizing = Marshal.PtrToStructure<DesktopNative.MinMaxInfo>(lParam);
                sizing.MinTrack.X = (int)Math.Ceiling(Math.Max(1, MinWidth));
                sizing.MinTrack.Y = (int)Math.Ceiling(Math.Max(1, MinHeight));
                if (double.IsFinite(MaxWidth) && MaxWidth < int.MaxValue) sizing.MaxTrack.X = (int)Math.Max(sizing.MinTrack.X, MaxWidth);
                if (double.IsFinite(MaxHeight) && MaxHeight < int.MaxValue) sizing.MaxTrack.Y = (int)Math.Max(sizing.MinTrack.Y, MaxHeight);
                if (HasCustomFrame && DesktopNative.GetMonitorInfo(DesktopNative.MonitorFromWindow(hwnd, 2), out var monitor))
                {
                    sizing.MaxPosition = new() { X = monitor.Work.Left - monitor.Monitor.Left, Y = monitor.Work.Top - monitor.Monitor.Top };
                    sizing.MaxSize = new() { X = monitor.Work.Right - monitor.Work.Left, Y = monitor.Work.Bottom - monitor.Work.Top };
                }
                Marshal.StructureToPtr(sizing, lParam, false);
                handled = true;
            }
            return IntPtr.Zero;
        }
        bool HasCustomFrame => style == WindowStyle.None || Shell.WindowChrome.GetWindowChrome(this) != null;
        readonly record struct Root(Native.Border Element, NativeWindowSurface? Surface, Scene? Previous);
        static Root CreateRoot()
        {
            var app=Application.Current; var previous=app.ConstructionScene;
            var surface=app.UseNativeWindows ? new NativeWindowSurface("Project-Z",app.StartupOptions.Width,app.StartupOptions.Height, deferPresentation: true) : null;
            var scene=surface?.Scene ?? app.ControlScene;
            app.ConstructionScene=scene;
            return new(new Native.Border(scene) { BackgroundColor=Microsoft.Xna.Framework.Color.Transparent, BorderThickness=0 },surface,previous);
        }
        public Window() : this(CreateRoot()) { }
        Window(Root root) : base(root.Element) { surface=root.Surface; previousConstructionScene=root.Previous; Width=Application.Current.StartupOptions.Width; Height=Application.Current.StartupOptions.Height; }
        public IntPtr NativeHandle => surface?.Handle ?? (NativeElement.OwnerScene?.sender() is { } game ? global::ProjectZ.Windows.Composition.WindowsComposition.ResolveHwnd(game) : IntPtr.Zero);
        /// <summary>Enable the Project-Z desktop shader on this window's native surface.</summary>
        public bool TrySetDesktopBackdrop(bool enabled, int captureFramesPerSecond)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(captureFramesPerSecond);
            if (surface == null) return false;
            surface.SetDesktopBackdrop(enabled, captureFramesPerSecond);
            return true;
        }
        public Microsoft.Xna.Framework.Color[] CaptureFrame() => surface?.CaptureFrame() ?? throw new InvalidOperationException("This window has no native surface.");
        public void SaveFrame(string path) { if(surface==null) throw new InvalidOperationException("This window has no native surface."); surface.SaveFrame(path); }
        string title="";
        public string Title { get => title; set { title=value; if(surface!=null) surface.Title=value; Changed(nameof(Title)); } }
        double left=double.NaN,top=double.NaN;
        public static readonly DependencyProperty LeftProperty=DependencyProperty.RegisterNative(nameof(Left),typeof(double),typeof(Window),new(double.NaN));
        public static readonly DependencyProperty TopProperty=DependencyProperty.RegisterNative(nameof(Top),typeof(double),typeof(Window),new(double.NaN));
        public double Left { get => ReadBounds().Left; set { left=value; Place(); Changed(nameof(Left)); } }
        public double Top { get => ReadBounds().Top; set { top=value; Place(); Changed(nameof(Top)); } }
        public new double Width { get => base.Width; set { base.Width=value; if(shown) ResizeSurface(); } }
        public new double Height { get => base.Height; set { base.Height=value; if(shown) ResizeSurface(); } }
        public Rect RestoreBounds { get; private set; }
        WindowStartupLocation? startupLocation;
        public WindowStartupLocation WindowStartupLocation
        {
            get => ResolveStartupLocation(startupLocation, left, top);
            set => startupLocation = value;
        }
        static WindowStartupLocation ResolveStartupLocation(WindowStartupLocation? requested, double x, double y) =>
            requested ?? (double.IsNaN(x) && double.IsNaN(y) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual);
        WindowState state;
        public WindowState WindowState
        {
            get => NativeHandle==IntPtr.Zero ? state : DesktopNative.IsIconic(NativeHandle) ? WindowState.Minimized : DesktopNative.IsZoomed(NativeHandle) ? WindowState.Maximized : WindowState.Normal;
            set { if(value==WindowState) return; if(WindowState==WindowState.Normal) RestoreBounds=ReadBounds(); state=value; if(shown) DesktopNative.ShowWindow(NativeHandle,value==WindowState.Minimized?6:value==WindowState.Maximized?3:9); StateChanged?.Invoke(this,EventArgs.Empty); Changed(nameof(WindowState)); }
        }
        WindowStyle style=WindowStyle.SingleBorderWindow;
        ResizeMode resize=ResizeMode.CanResize;
        bool taskbar=true,topmost;
        public WindowStyle WindowStyle { get => style; set { style=value; ApplyStyles(); } }
        public ResizeMode ResizeMode { get => resize; set { resize=value; ApplyStyles(); } }
        public bool ShowInTaskbar { get => taskbar; set { taskbar=value; ApplyStyles(); } }
        public bool Topmost { get => topmost; set { topmost=value; if(NativeHandle!=IntPtr.Zero) DesktopNative.SetWindowPos(NativeHandle,value?new IntPtr(-1):new IntPtr(-2),0,0,0,0,3|16); } }
        public bool ShowActivated { get; set; }=true;
        bool allowsTransparency;
        double layeredOpacity = 1;
        public bool AllowsTransparency
        {
            get => allowsTransparency;
            set
            {
                if (value == allowsTransparency) return;
                if (shown) throw new InvalidOperationException("AllowsTransparency must be set before the window is shown.");
                allowsTransparency = value;
            }
        }
        public override double Opacity
        {
            get => shown && allowsTransparency && surface != null ? layeredOpacity : base.Opacity;
            set
            {
                if (!shown || !allowsTransparency || surface == null) { base.Opacity = value; return; }
                layeredOpacity = Math.Clamp(value, 0, 1);
                surface.SetLayeredOpacity(layeredOpacity);
                Changed(nameof(Opacity));
            }
        }
        public SizeToContent SizeToContent { get; set; }
        public Media.ImageSource? Icon { get; set; }
        Window? owner;
        public Window? Owner { get => owner; set { if(value==this) throw new ArgumentException("A window cannot own itself."); owner=value; surface?.SetOwner(value?.NativeHandle ?? IntPtr.Zero); } }
        bool? dialogResult;
        bool modal;
        public bool? DialogResult { get => dialogResult; set { dialogResult=value; if(modal && value.HasValue) Close(); } }
        public event EventHandler? SourceInitialized;
        public event EventHandler? StateChanged;
        public event EventHandler? Activated;
        public event EventHandler? Deactivated;
        public event EventHandler? LocationChanged;
        bool active;
        long nextNativeFrame;
        Rect lastBounds;
        internal void ShowNativeWindow()
        {
            Application.Current.ConstructionScene=previousConstructionScene;
            Visibility=Visibility.Visible; if(surface==null) return;
            if (allowsTransparency)
            {
                layeredOpacity = base.Opacity;
                // Window opacity applies once to the completed surface, including overlapping content.
                NativeElement.Opacity = 1;
                surface.EnableLayeredPresentation(layeredOpacity);
                if (topmost) DesktopNative.SetWindowPos(NativeHandle, new IntPtr(-1), 0, 0, 0, 0, 3 | 16);
            }
            if (messageSource == null) { messageSource = Interop.HwndSource.FromHwnd(NativeHandle); messageSource?.AddHook(WindowMessage); }
            ApplyStyles(); ResizeSurface();
            PlaceAtStartup(); surface.SetVisible(true);
            DesktopNative.ShowWindow(NativeHandle,state==WindowState.Minimized?6:state==WindowState.Maximized?3:ShowActivated?5:4);
            SourceInitialized?.Invoke(this,EventArgs.Empty);
            if(ShowActivated) Activate();
        }
        // The first Show runs after styles and buffer sizing. GetWindowRect and
        // the monitor work area share a coordinate space, including at mixed DPI.
        void PlaceAtStartup()
        {
            if (WindowStartupLocation == WindowStartupLocation.Manual) { Place(); return; }
            IntPtr hwnd = NativeHandle;
            IntPtr ownerHandle = DesktopNative.GetWindowLongPtr(hwnd, -8);
            IntPtr monitor = ownerHandle != IntPtr.Zero ? DesktopNative.MonitorFromWindow(ownerHandle, 2) :
                DesktopNative.GetCursorPos(out var cursor) ? DesktopNative.MonitorFromPoint(cursor, 2) : DesktopNative.MonitorFromWindow(hwnd, 2);
            Rect work = DesktopNative.GetMonitorInfo(monitor, out var info)
                ? new(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top)
                : SystemParameters.WorkArea;
            Rect anchor = work;
            if (WindowStartupLocation == WindowStartupLocation.CenterOwner && ownerHandle != IntPtr.Zero &&
                !DesktopNative.IsIconic(ownerHandle) && DesktopNative.GetWindowRect(ownerHandle, out var bounds))
                anchor = new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);

            var size = ReadBounds();
            Move(size);
            // Moving the hidden HWND onto another display can update the
            // non-client frame. Recenter once using its actual new dimensions.
            var moved = ReadBounds();
            if (moved.Width != size.Width || moved.Height != size.Height) Move(moved);

            void Move(Rect window)
            {
                var position = CenterInWorkArea(window, anchor, work);
                DesktopNative.SetWindowPos(hwnd, IntPtr.Zero, (int)position.X, (int)position.Y, 0, 0, 1 | 4 | 16);
            }
        }
        static Point CenterInWorkArea(Rect window, Rect anchor, Rect work)
        {
            static double Center(double origin, double span, double size, double start, double end)
                => Math.Clamp(Math.Floor(origin + (span - size) / 2), start, Math.Max(start, end - size));
            return new(Center(anchor.Left, anchor.Width, window.Width, work.Left, work.Right),
                       Center(anchor.Top, anchor.Height, window.Height, work.Top, work.Bottom));
        }
        void ResizeSurface() { if(surface!=null) surface.Resize((int)Math.Clamp(Width,1,16384),(int)Math.Clamp(Height,1,16384)); }
        Rect ReadBounds() { if(NativeHandle!=IntPtr.Zero && DesktopNative.GetWindowRect(NativeHandle,out var r)) return new(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top); return new(double.IsNaN(left)?0:left,double.IsNaN(top)?0:top,Width,Height); }
        void Place() { if(NativeHandle==IntPtr.Zero || double.IsNaN(left)&&double.IsNaN(top)) return; var r=ReadBounds(); DesktopNative.SetWindowPos(NativeHandle,IntPtr.Zero,(int)(double.IsNaN(left)?r.X:left),(int)(double.IsNaN(top)?r.Y:top),0,0,1|4|16); }
        internal void ApplyStyles()
        {
            if(NativeHandle==IntPtr.Zero) return;
            long flags=DesktopNative.GetWindowLongPtr(NativeHandle,-16).ToInt64(); flags &= ~0x00cf0000L;
            if(!HasCustomFrame) flags|=0x00c80000L;
            if(resize!=ResizeMode.NoResize) flags|=0x00020000;
            if(resize is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip) flags|=0x00050000;
            DesktopNative.SetWindowLongPtr(NativeHandle,-16,new IntPtr(flags));
            long ex=DesktopNative.GetWindowLongPtr(NativeHandle,-20).ToInt64(); ex &= ~(0x00040080L);
            ex|=taskbar && style!=WindowStyle.ToolWindow?0x00040000L:0x80L;
            DesktopNative.SetWindowLongPtr(NativeHandle,-20,new IntPtr(ex));
            DesktopNative.SetWindowPos(NativeHandle,IntPtr.Zero,0,0,0,0,1|2|4|16|32);
        }
        public bool Activate() { if(NativeHandle==IntPtr.Zero) return false; return DesktopNative.SetForegroundWindow(NativeHandle); }
        public void DragMove() { if(NativeHandle==IntPtr.Zero) return; DesktopNative.ReleaseCapture(); DesktopNative.SendMessage(NativeHandle,0xA1,new IntPtr(2),IntPtr.Zero); }
        public static Window? GetWindow(DependencyObject element)
        {
            if(element is Window window) return window;
            if(element is FrameworkElement fe) for(var parent=fe.Parent;parent!=null;parent=parent.Parent) if(parent is Window found) return found;
            if(element is UIElement visual) return Application.Current.Windows.FirstOrDefault(w=>ReferenceEquals(w.NativeElement.OwnerScene,visual.NativeElement.OwnerScene));
            return null;
        }
        public bool? ShowDialog()
        {
            if(surface==null) throw new InvalidOperationException("A native host is required for a modal window.");
            modal=true; Show(); var ownerHandle=Owner?.NativeHandle ?? IntPtr.Zero;
            if(ownerHandle!=IntPtr.Zero) DesktopNative.EnableWindow(ownerHandle,false);
            try { while(!IsDisposed && !Application.Current.ShutdownRequested) { Application.Current.Dispatcher.Pump(); Application.Current.PumpWindows(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(1); } }
            finally { modal=false; if(ownerHandle!=IntPtr.Zero) { DesktopNative.EnableWindow(ownerHandle,true); Owner?.Activate(); } }
            return dialogResult ?? false;
        }
        internal void RenderNativeFrame()
        {
            if(surface==null || rendering || IsDisposed || Visibility!=Visibility.Visible) return;
            if(surface.IsClosed) { Close(); return; }
            var current=DesktopNative.GetForegroundWindow()==NativeHandle;
            if(current!=active) { active=current; nextNativeFrame=0; if(current) Activated?.Invoke(this,EventArgs.Empty); else Deactivated?.Invoke(this,EventArgs.Empty); }
            if (DesktopNative.IsIconic(NativeHandle)) return;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            int frameLimit = current ? Application.Current.StartupOptions.FramesPerSecond : Math.Min(15, Application.Current.StartupOptions.FramesPerSecond);
            long period = System.Diagnostics.Stopwatch.Frequency / frameLimit;
            if (now < nextNativeFrame) return;
            nextNativeFrame = nextNativeFrame == 0 || now - nextNativeFrame >= period ? now + period : nextNativeFrame + period;
            rendering=true;
            try
            {
                var bounds=ReadBounds(); if(bounds!=lastBounds) { lastBounds=bounds; LocationChanged?.Invoke(this,EventArgs.Empty); }
                if (IsDisposed) return;
                if (DesktopNative.GetClientRect(NativeHandle, out var client))
                {
                    int width = client.Right - client.Left, height = client.Bottom - client.Top;
                    if (width > 0 && height > 0 && (NativeElement.Size.X != width || NativeElement.Size.Y != height))
                    {
                        surface.Resize(width, height);
                        // MonoGame's presentation change can resize the HWND
                        // again using its own frame assumptions. Keep the size
                        // Windows already assigned to this imported window.
                        if (ReadBounds() != bounds)
                            DesktopNative.SetWindowPos(NativeHandle, IntPtr.Zero, (int)bounds.X, (int)bounds.Y,
                                (int)bounds.Width, (int)bounds.Height, 4 | 16);
                        // OS sizing changes the arrangement slot, not XAML's
                        // authored sizes or the scale used to draw controls.
                        NativeElement.Size = new(width, height);
                    }
                }
                if (!IsDisposed) surface.RenderFrame(false);
            }
            finally { rendering=false; if(pendingSurfaceDispose) { surface.Dispose(); surface=null; } }
        }
        public override void Dispose()
        {
            if(IsDisposed) return; base.Dispose();
            messageSource?.RemoveHook(WindowMessage); messageSource?.Dispose();messageSource=null;
            if(Application.Current.ConstructionScene==NativeElement.OwnerScene) Application.Current.ConstructionScene=previousConstructionScene;
            if(rendering) pendingSurfaceDispose=true; else { surface?.Dispose(); surface=null; }
        }
    }
    internal static class DesktopNative
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Bounds { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct NativePoint { public int X,Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct MinMaxInfo { public NativePoint Reserved,MaxSize,MaxPosition,MinTrack,MaxTrack; }
        [StructLayout(LayoutKind.Sequential)] internal struct MonitorInfo { public int Size; public Bounds Monitor,Work; public uint Flags; }
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
        [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")] static extern bool ReadMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        internal static bool GetMonitorInfo(IntPtr monitor,out MonitorInfo info) { info=new() { Size=Marshal.SizeOf<MonitorInfo>() }; return ReadMonitorInfo(monitor,ref info); }
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr window,out Bounds bounds);
        [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr window,out Bounds bounds);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr window,int command);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] internal static extern IntPtr GetWindowLongPtr(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] internal static extern IntPtr SetWindowLongPtr(IntPtr window,int index,IntPtr value);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool EnableWindow(IntPtr window,bool enabled);
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern bool SystemParametersInfo(uint action,uint parameter,[MarshalAs(UnmanagedType.Bool)] out bool value,uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);
    }
}
namespace ProjectZ.WpfCompatibility.Interop
{
    public class WindowInteropHelper(Window window)
    {
        public IntPtr Handle=>window.NativeHandle;
        public IntPtr EnsureHandle()=>Handle;
        public IntPtr Owner { get=>DesktopNative.GetWindowLongPtr(Handle,-8); set=>DesktopNative.SetWindowLongPtr(Handle,-8,value); }
    }
}

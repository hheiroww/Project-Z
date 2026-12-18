using System.Diagnostics;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ProjectZ;
using ProjectZ.RuntimeDiagnostics;
using ProjectZ.ShaderEditor;
using ProjectZ.Shared.Content;
using ProjectZ.Shared.Drawing;
using ProjectZ.Shared.Drawing.UI;
using ProjectZ.Shared.Drawing.UI.Advanced;
using ProjectZ.Shared.Drawing.UI.Input;
using ProjectZ.Windows.Composition;
using Point = Microsoft.Xna.Framework.Point;

internal static class GalleryProbe
{
    private sealed class HostGame : Game { }
    private sealed class DeviceService(GraphicsDevice device) : IGraphicsDeviceService
    {
        public GraphicsDevice GraphicsDevice => device;
        public event EventHandler<EventArgs>? DeviceCreated { add { } remove { } }
        public event EventHandler<EventArgs>? DeviceDisposing { add { } remove { } }
        public event EventHandler<EventArgs>? DeviceReset { add { } remove { } }
        public event EventHandler<EventArgs>? DeviceResetting { add { } remove { } }
    }

    // DX11 fixture. Exercise the native view and its renderer without opening or interacting with a desktop window.
    public static void Run(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new ArgumentException("Supply an absolute gallery output directory.");
        foreach (string key in new[] { "PROJECTZ_SHADER_EDITOR_STAGING", "PROJECTZ_SHADER_EDITOR_SETTINGS" })
            if (!Path.IsPathFullyQualified(Environment.GetEnvironmentVariable(key) ?? "")) throw new ArgumentException($"Set {key} to the test's staging directory.");
        ApplicationDiagnostics.Initialize(new DiagnosticOptions { Enabled = false });
        Directory.CreateDirectory(directory);
        using var form = new System.Windows.Forms.Form();
        using var device = new GraphicsDevice(GraphicsAdapter.DefaultAdapter, GraphicsProfile.HiDef,
            new PresentationParameters { DeviceWindowHandle = form.Handle, BackBufferWidth = 1380, BackBufferHeight = 790,
                BackBufferFormat = SurfaceFormat.Color, DepthStencilFormat = DepthFormat.Depth24Stencil8, PresentationInterval = PresentInterval.Immediate });
        using var game = new HostGame();
        game.Services.AddService(typeof(IGraphicsDeviceService), new DeviceService(device));
        game.Services.AddService(typeof(GraphicsDevice), device);
        using var batch = new SpriteBatch(device);
        game.Services.AddService(typeof(SpriteBatch), batch);
        var resources = new ContentContainer(game.Content, device);
        resources.LoadVectorFontsOnly();
        game.Services.AddService(typeof(ContentContainer), resources);
        using var manager = new SceneManager(game, 1000) { UseExternalInput = true, AutoResizeViewport = false, ExternalViewportSize = new Point(1380, 790) };
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(Shaders).Assembly.GetType("ProjectZ.Windows.ShaderEditing.ShaderEditorScene", true)!;
        var published = new List<string>();
        var receipts = new Queue<ShaderGraphReceipt>();
        Action<byte[], string> receive = (_, graph) => published.Add(graph);
        Func<ShaderGraphReceipt?> take = () => receipts.Count == 0 ? null : receipts.Dequeue();
        Action ignore = () => { };
        var scene = (Scene)type.GetConstructors(members).Single().Invoke([manager, form, null, null, receive, ignore, ignore, ignore, take, true, false, true]);
        manager.AddScene("shader-editor", scene);
        manager.ActiveScene = scene;
        scene.Quality.PpiPerfectText = true;
        object? Invoke(string name, params object[] args) => type.GetMethod(name, members)!.Invoke(scene, args);
        T Field<T>(string name) => (T)type.GetField(name, members)!.GetValue(scene)!;
        var chrome = type.Assembly.GetType("ProjectZ.Windows.ShaderEditing.ShaderEditorChrome", true)!;
        var appearance = chrome.GetMethod("CreateAppearance", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [new WindowAppearanceSettings()])!;
        Invoke("ApplyAppearance", appearance);
        var clock = Stopwatch.StartNew();
        var results = Field<ListBox>("presetResults");
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Console.WriteLine($"PASS {message}");
        }
        void Frame(RenderTarget2D target)
        {
            var time = new GameTime(clock.Elapsed, TimeSpan.FromSeconds(1 / 60d));
            manager.Tick(time);
            Invoke("UpdateEditor");
            device.SetRenderTarget(target);
            manager.Draw(time);
            device.SetRenderTarget(null);
            if (form.Visible || SceneElement.RenderExceptionCount != 0)
                throw new InvalidOperationException("Unexpected window or rendering failure. " + SceneElement.FirstRenderException);
        }
        void Capture(int width, int height, string name, bool animate = true)
        {
            manager.ExternalViewportSize = new Point(width, height);
            Invoke("Arrange", width, height);
            using var target = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8, 0, RenderTargetUsage.PreserveContents);
            Frame(target);
            if (animate)
            {
                var deadline = clock.Elapsed + TimeSpan.FromSeconds(25);
                var preview = Field<ImageElement>("presetPreview");
                while (preview.VisualEffect is null && clock.Elapsed < deadline)
                {
                    Thread.Sleep(40);
                    Frame(target);
                }
                Check(preview.VisualEffect != null, "Selected shader compiled and rendered in the gallery");
            }
            else
            {
                var deadline = clock.Elapsed + TimeSpan.FromSeconds(25);
                while (Field<ImageElement>("image").VisualEffect?.ShaderGraphJson != published.Last() && clock.Elapsed < deadline)
                {
                    Thread.Sleep(40);
                    Frame(target);
                }
                Check(Field<ImageElement>("image").VisualEffect?.ShaderGraphJson == published.Last(), "Editor preview has the accepted generator revision");
            }
            Frame(target);
            using var stream = File.Create(Path.Combine(directory, name + ".png"));
            target.SaveAsPng(stream, width, height);
        }
        try
        {
            Capture(1380, 790, "gallery");
            Check(results.Items.Count == ShaderPresets.All.Count && results.SelectedItem == "Nebula Simulator", "Hosted gallery shows pixel shaders and starts on Nebula Simulator");
            Invoke("ToggleFavorite");
            Invoke("PlayPreset");
            var paused = Field<Stopwatch>("presetClock");
            Check(!paused.IsRunning, "Preview pauses");
            Invoke("RestartPreset");
            Check(paused.IsRunning, "Preview restarts");
            Invoke("BrowseShortcut", Keys.Right);
            Capture(1010, 560, "gallery-compact");
            Check(results.SelectedIndex == 1 && published.Count == 0, "Keyboard navigation and browsing leave the host and current draft unchanged");
            var search = Field<Textbox>("presetSearch");
            search.Text = "No results for this phrase";
            Invoke("FilterPresets");
            Check(results.Items.Count == 0 && results.SelectedIndex == -1, "Empty search clears selection");
            search.Text = "Nebula Simulator";
            Invoke("FilterPresets");
            Check(results.Items.Count == 1, "Search finds the new simulator");
            Invoke("LoadSelectedPreset");
            Invoke("UpdateEditor");
            Check(published.Count == 1 && ShaderDocument.Parse(published[0]).Name == "Nebula Simulator", "Explicit selection publishes exactly one graph by default");
            var graph = Field<ShaderDocument>("document");
            var field = graph.Nodes.First(node => node.Kind == "PzFraming");
            foreach (double value in new[] { 1.2, 1.5, 1.7 })
            {
                field.Values[0] = value;
                Invoke("GraphChanged", scene, EventArgs.Empty);
                Invoke("UpdateEditor");
            }
            Check(published.Count == 1, "Live updates wait for host acknowledgment");
            receipts.Enqueue(new(published[0], null));
            Invoke("UpdateEditor");
            Check(published.Count == 2 && ShaderDocument.Parse(published[1]).Nodes.First(node => node.Id == field.Id).Values[0] == 1.7,
                "Only the newest revision is sent when the host catches up");
            receipts.Enqueue(new(published[1], "Expected rejection"));
            Invoke("UpdateEditor");
            Check(published.Count == 2, "Rejected edits remain editable without resubmission loops");
            Invoke("RunShader");
            Check(published.Count == 3, "Manual Apply retries a rejected graph");
            receipts.Enqueue(new(published[2], null));
            Invoke("UpdateEditor");
            Capture(1380, 790, "graph", false);
            var live = (CheckBox)type.GetMethod("Find", members)!.MakeGenericMethod(typeof(CheckBox)).Invoke(scene, ["LiveApply"])!;
            live.IsChecked = false;
            field.Values[0] = 1.9;
            Invoke("GraphChanged", scene, EventArgs.Empty);
            Invoke("UpdateEditor");
            Check(published.Count == 3, "Turning off Live Apply keeps subsequent changes local");
            live.IsChecked = true;
            Invoke("UpdateEditor");
            Check(published.Count == 4, "Turning Live Apply back on sends the pending draft");
        }
        finally
        {
            ((Task)Invoke("CancelCompilationAsync")!).GetAwaiter().GetResult();
        }
    }
}

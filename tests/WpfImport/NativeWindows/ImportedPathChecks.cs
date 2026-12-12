using System.Xml.Linq;
using Microsoft.Xna.Framework;
using ProjectZ.WpfCompatibility;
using ProjectZ.WpfCompatibility.Controls;
using ProjectZ.WpfCompatibility.Media;
using ImportedPath = ProjectZ.WpfCompatibility.Shapes.Path;

internal static class ImportedPathChecks
{
    internal static void Run()
    {
        var markup = Path.GetFullPath("imported-paths.xaml");
        File.WriteAllText(markup, """
            <UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Width="240" Height="140">
                <UserControl.Resources><SolidColorBrush x:Key="IndicatorBrush" Color="#FF4020"/></UserControl.Resources>
                <Canvas>
                    <Button Name="Action" Canvas.Left="12" Canvas.Top="12" Width="44" Height="40" Padding="5"
                            Background="#202020" Foreground="#20FF40">
                        <Viewbox Width="24" Height="22">
                            <Path x:Name="Icon" Data="M 2,2 L 12,8 L 2,14 M 16,2 L 16,14"
                                  Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}"
                                  StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
                        </Viewbox>
                    </Button>
                    <Path x:Name="Indicator" Width="32" Height="18" Canvas.Left="76" Canvas.Top="20"
                          Data="M 0 0 L 32 9 L 0 18 Z" Stretch="Fill" Fill="{StaticResource IndicatorBrush}"
                          IsHitTestVisible="False">
                        <Path.RenderTransform><TranslateTransform x:Name="Offset"/></Path.RenderTransform>
                        <Path.Effect><DropShadowEffect BlurRadius="6" ShadowDepth="0" Opacity="0.4" Color="#802010"/></Path.Effect>
                    </Path>
                    <Path x:Name="Unsupported" Width="20" Height="20" Canvas.Left="170" Canvas.Top="30"
                          Data="M0,0 C10,0 10,10 20,10" Stretch="Fill" Fill="Yellow"/>
                </Canvas>
            </UserControl>
            """);

        var unsupported = XDocument.Parse("""
            <UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <Viewbox Width="20" Height="20"><Path Data="M0,0 C10,0 10,10 20,10" /></Viewbox>
            </UserControl>
            """);
        var oldFallbacks = MarkupTranslation.Translate(unsupported);
        Require(oldFallbacks.Any(fallback => fallback.EndsWith("}Path", StringComparison.Ordinal)) &&
            oldFallbacks.Any(fallback => fallback.EndsWith("}Viewbox", StringComparison.Ordinal)),
            "unsupported curved paths retain their existing import fallback");

        using var surface = new NativeWindowSurface("Project-Z imported paths", 240, 140);
        surface.SetVisible(false);
        using var app = new Application(surface.Scene);
        using var view = new UserControl();
        XamlLoader.Initialize(view, markup);
        surface.Scene.BackgroundColor = Microsoft.Xna.Framework.Color.Black;
        surface.Scene.AddElement(view.NativeElement);
        var button = (Button)view.FindName("Action")!;
        var icon = (ImportedPath)view.FindName("Icon")!;
        var indicator = (ImportedPath)view.FindName("Indicator")!;
        var offset = (TranslateTransform)view.FindName("Offset")!;
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        surface.RenderFrame();

        var iconBounds = icon.NativeElement.Rectangle;
        var indicatorBounds = indicator.NativeElement.Rectangle;
        Require(iconBounds.Width == 24 && iconBounds.Height == 22 &&
            button.NativeElement.Rectangle.Contains(iconBounds) &&
            Math.Abs(button.NativeElement.Rectangle.Center.X - iconBounds.Center.X) <= 1 &&
            Math.Abs(button.NativeElement.Rectangle.Center.Y - iconBounds.Center.Y) <= 1,
            "the fixed Viewbox centers and sizes the Path in the button");
        var pixels = surface.CaptureFrame();
        Require(Count(pixels, iconBounds, color => color.G > 200 && color.R < 60) > 18,
            "open rounded strokes with multiple figures render with the ancestor foreground");
        var unsupportedPath = (ImportedPath)view.FindName("Unsupported")!;
        Require(unsupportedPath.NativeElement.SuppressVisual && unsupportedPath.NativeElement.isMouseBypassEnabled &&
            Count(pixels, unsupportedPath.NativeElement.Rectangle, color => color.R > 180 && color.G > 180) == 0,
            "an unsupported named path keeps its field type and empty noninteractive visual");
        Require(Count(pixels, indicatorBounds, color => color.R > 220 && color.G < 90) > 130,
            "a closed filled Path paints its original geometry with the native effect");
        surface.DispatchClick(iconBounds.Center.X, iconBounds.Center.Y);
        Require(clicks == 1, "the path inside a button leaves pointer activation on the button");

        button.Foreground = new SolidColorBrush(ProjectZ.WpfCompatibility.Media.Color.FromRgb(30, 40, 255));
        offset.X = 44;
        surface.RenderFrame();
        pixels = surface.CaptureFrame();
        Require(Count(pixels, iconBounds, color => color.B > 200 && color.G < 100) > 18,
            "updating a bound brush repaints the stroke");
        Require(indicator.NativeElement.Rectangle.Left == indicatorBounds.Left + 44 &&
            Count(pixels, indicator.NativeElement.Rectangle, color => color.R > 220 && color.G < 90) > 130 &&
            Count(pixels, indicatorBounds, color => color.R > 220 && color.G < 90) == 0,
            "the named translate transform moves the filled pixels with their visual");
        Console.WriteLine("IMPORTED_PATHS_READY");
    }

    static int Count(Microsoft.Xna.Framework.Color[] pixels, Rectangle region, Func<Microsoft.Xna.Framework.Color, bool> matches)
    {
        var count = 0;
        for (int row = region.Top; row < region.Bottom; row++)
            for (int column = region.Left; column < region.Right; column++)
                if (matches(pixels[row * 240 + column])) count++;
        return count;
    }

    static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}

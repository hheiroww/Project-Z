using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using DrawingColor = System.Drawing.Color;

namespace ProjectZ.WpfCompatibility.Media
{
    internal sealed class LinePathGeometry(LinePathData.Figure[] figures) : Geometry
    {
        internal IReadOnlyList<LinePathData.Figure> Figures { get; } = figures;
    }
}

namespace ProjectZ.WpfCompatibility.Shapes
{
    /// <summary>An imported straight-line path rendered through the native image surface.</summary>
    public sealed class Path : Controls.Image
    {
        Media.Geometry? data;
        Media.Brush? fill;
        Media.Brush? stroke;
        double thickness = 1;
        Media.PenLineCap startLineCap;
        Media.PenLineCap endLineCap;
        Media.PenLineJoin lineJoin;

        public Path() { }
        internal Path(global::ProjectZ.Shared.Drawing.UI.SceneElement native) : base(native) { }

        public Media.Geometry? Data
        {
            get => data;
            set { if (ReferenceEquals(data, value)) return; data = value; UpdateImage(); Changed(nameof(Data)); }
        }

        public Media.Brush? Fill { get => fill; set => SetBrush(ref fill, value, nameof(Fill)); }
        public Media.Brush? Stroke { get => stroke; set => SetBrush(ref stroke, value, nameof(Stroke)); }
        public double StrokeThickness
        {
            get => thickness;
            set
            {
                if (!double.IsFinite(value) || value < 0 || value > 1_000_000)
                    throw new ArgumentOutOfRangeException(nameof(value));
                if (thickness == value) return;
                thickness = value;
                UpdateImage();
            }
        }

        public Media.PenLineCap StrokeStartLineCap
        {
            get => startLineCap;
            set { if (startLineCap == value) return; startLineCap = value; UpdateImage(); }
        }

        public Media.PenLineCap StrokeEndLineCap
        {
            get => endLineCap;
            set { if (endLineCap == value) return; endLineCap = value; UpdateImage(); }
        }

        public Media.PenLineJoin StrokeLineJoin
        {
            get => lineJoin;
            set { if (lineJoin == value) return; lineJoin = value; UpdateImage(); }
        }

        void SetBrush(ref Media.Brush? property, Media.Brush? value, string name)
        {
            if (ReferenceEquals(property, value)) return;
            if (property != null) property.PropertyChanged -= BrushChanged;
            property = value;
            if (property != null) property.PropertyChanged += BrushChanged;
            UpdateImage();
            Changed(name);
        }

        void BrushChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (Dispatcher.CheckAccess()) UpdateImage();
            else _ = Dispatcher.InvokeAsync(UpdateImage);
        }

        void UpdateImage()
        {
            if (IsDisposed) return;
            var fillColor = BrushColor(fill);
            var strokeColor = BrushColor(stroke);
            if (data is not Media.LinePathGeometry geometry || (fillColor.A == 0 && (strokeColor.A == 0 || thickness == 0)))
            {
                if (Source != null) Source = null;
                return;
            }

            using var outline = new GraphicsPath(FillMode.Alternate);
            foreach (var figure in geometry.Figures)
            {
                outline.StartFigure();
                outline.AddLines(figure.Points);
                if (figure.Closed) outline.CloseFigure();
            }

            using var pen = strokeColor.A > 0 && thickness > 0 ? new Pen(strokeColor, (float)thickness)
            {
                StartCap = Enum.Parse<LineCap>(startLineCap.ToString()),
                EndCap = Enum.Parse<LineCap>(endLineCap.ToString()),
                LineJoin = Enum.Parse<LineJoin>(lineJoin.ToString())
            } : null;
            var bounds = outline.GetBounds();
            if (pen != null)
            {
                using var widened = (GraphicsPath)outline.Clone();
                widened.Widen(pen);
                bounds = widened.GetBounds();
            }

            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                if (Source != null) Source = null;
                return;
            }

            // Keep the master texture bounded, including when an imported path
            // uses coordinates very different from its viewport's dimensions.
            const int maximumDimension = 1024;
            var scale = Math.Min(4, (maximumDimension - 2) / Math.Max(bounds.Width, bounds.Height));
            var width = (int)Math.Ceiling(bounds.Width * scale) + 2;
            var height = (int)Math.Ceiling(bounds.Height * scale) + 2;
            using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var fit = new Matrix(scale, 0, 0, scale, 1 - bounds.X * scale, 1 - bounds.Y * scale);
                graphics.Transform = fit;
                if (fillColor.A > 0)
                {
                    using var brush = new SolidBrush(fillColor);
                    graphics.FillPath(brush, outline);
                }
                if (pen != null) graphics.DrawPath(pen, outline);
            }
            Source = Media.Imaging.BitmapSource.FromDesktopBitmap(bitmap);
        }

        static DrawingColor BrushColor(Media.Brush? brush)
        {
            if (brush is not Media.SolidColorBrush solid) return DrawingColor.Transparent;
            var color = solid.Color;
            return DrawingColor.FromArgb((int)Math.Round(color.A * Math.Clamp(solid.Opacity, 0, 1)), color.R, color.G, color.B);
        }

        public override void Dispose()
        {
            if (fill != null) fill.PropertyChanged -= BrushChanged;
            if (stroke != null) stroke.PropertyChanged -= BrushChanged;
            base.Dispose();
        }
    }
}

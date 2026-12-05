using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace ProjectZ.StudioScenes;

internal enum TerrainReliefBrushMode { Raise, Lower, Grayscale, Smooth, Erase }

internal sealed class TerrainReliefPainter : Form
{
    private static readonly Color ControlBack = Color.FromArgb(30, 43, 62);
    private static readonly Color ControlText = Color.FromArgb(228, 239, 250);
    private readonly TerrainReliefCanvas _canvas;

    internal TerrainReliefPainter(string? source)
    {
        Text = "Paint terrain elevation";
        ClientSize = new Size(720, 690);
        MinimumSize = new Size(590, 530);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(18, 24, 34);
        ForeColor = Color.FromArgb(223, 235, 247);
        _canvas = new TerrainReliefCanvas(source) { Dock = DockStyle.Fill };
        var settings = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(9, 9, 0, 0) };
        var modes = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            BackColor = ControlBack, ForeColor = ControlText, Width = 105, AccessibleName = "Brush mode" };
        modes.Items.AddRange(Enum.GetNames<TerrainReliefBrushMode>());
        modes.SelectedIndex = 0;
        var size = Number(1, 180, 32, "Brush size");
        var strength = Number(1, 100, 55, "Brush strength and alpha percent");
        var gray = Number(0, 255, 192, "Grayscale height");
        gray.Enabled = false;
        modes.SelectedIndexChanged += (_, _) =>
        {
            _canvas.Mode = (TerrainReliefBrushMode)modes.SelectedIndex;
            gray.Enabled = _canvas.Mode == TerrainReliefBrushMode.Grayscale;
        };
        size.ValueChanged += (_, _) => { _canvas.BrushSize = (int)size.Value; _canvas.Invalidate(); };
        strength.ValueChanged += (_, _) => _canvas.Strength = (float)strength.Value / 100;
        gray.ValueChanged += (_, _) => _canvas.Gray = (int)gray.Value;
        settings.Controls.AddRange([modes, Caption("Size"), size, Caption("Strength %"), strength, Caption("Gray"), gray]);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 94, Padding = new Padding(9, 4, 0, 0), WrapContents = true };
        var instructions = Caption("White raises the terrain, black lowers it, and transparency preserves the generated height.");
        instructions.Width = 550;
        actions.Controls.Add(instructions);
        actions.SetFlowBreak(instructions, true);
        var undo = Button("Undo", DialogResult.None);
        var save = Button("Save as new PNG", DialogResult.OK);
        var cancel = Button("Cancel", DialogResult.Cancel);
        undo.Enabled = save.Enabled = false;
        undo.Click += (_, _) => _canvas.Undo();
        _canvas.HistoryChanged += (_, _) => undo.Enabled = save.Enabled = _canvas.CanUndo;
        actions.Controls.AddRange([undo, save, cancel]);
        CancelButton = cancel;
        Controls.Add(_canvas);
        Controls.Add(settings);
        Controls.Add(actions);
    }

    internal void SaveNewPng(string path) => _canvas.SaveNewPng(path);

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.Z)) return base.ProcessCmdKey(ref message, keyData);
        _canvas.Undo();
        return true;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(9, 5, 4, 3) };

    private static NumericUpDown Number(int min, int max, int value, string name) => new()
    {
        Minimum = min, Maximum = max, Value = value, Width = 58, AccessibleName = name,
        BackColor = ControlBack, ForeColor = ControlText
    };

    private static Button Button(string text, DialogResult result) => new()
    {
        Text = text, AutoSize = true, DialogResult = result, BackColor = ControlBack, ForeColor = ControlText,
        FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false
    };
}

internal sealed class TerrainReliefCanvas : Control
{
    private const int Side = 512;
    private const int UndoLimit = 16;
    private readonly int[] _pixels = new int[Side * Side];
    private readonly LinkedList<int[]> _history = new();
    private readonly Bitmap _image = new(Side, Side, PixelFormat.Format32bppArgb);
    private Rectangle _drawBounds;
    private Point _cursor;
    private bool _inside;
    private bool _drawing;
    private Vector2 _lastPoint;
    private int[]? _strokeSource;

    internal TerrainReliefBrushMode Mode { get; set; }
    internal int BrushSize { get; set; } = 32;
    internal float Strength { get; set; } = .55f;
    internal int Gray { get; set; } = 192;
    internal bool CanUndo => _history.Count > 0;
    internal event EventHandler? HistoryChanged;

    internal TerrainReliefCanvas(string? source)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        AccessibleName = "Terrain height map painting canvas";
        Cursor = Cursors.Cross;
        if (source is null) return;
        var original = TerrainImage.Load(source, Side);
        for (var y = 0; y < Side; y++)
        for (var x = 0; x < Side; x++)
        {
            var sample = original.Sample(new Vector2(x, y) / (Side - 1), clamp: true, alphaWeighted: true);
            var gray = Vector3.Dot(new Vector3(sample.X, sample.Y, sample.Z), new Vector3(.2126f, .7152f, .0722f));
            _pixels[y * Side + x] = TerrainReliefBrush.Pack(gray, sample.W);
        }
        Upload();
    }

    internal void SaveNewPng(string path)
    {
        using var encoded = new MemoryStream();
        _image.Save(encoded, ImageFormat.Png);
        encoded.Position = 0;
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoded.CopyTo(stream);
    }

    internal void Undo()
    {
        if (_drawing || _history.Last is not { } previous) return;
        previous.Value.CopyTo(_pixels, 0);
        _history.RemoveLast();
        Upload();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.Clear(Color.FromArgb(12, 17, 25));
        var extent = Math.Min(ClientSize.Width - 28, ClientSize.Height - 16);
        if (extent <= 0) return;
        _drawBounds = new Rectangle((ClientSize.Width - extent) / 2, (ClientSize.Height - extent) / 2, extent, extent);
        var graphics = e.Graphics;
        var clip = graphics.Save();
        graphics.SetClip(_drawBounds);
        const int cell = 16;
        using var light = new SolidBrush(Color.FromArgb(70, 78, 90));
        using var dark = new SolidBrush(Color.FromArgb(42, 50, 62));
        for (var y = 0; y < extent; y += cell)
        for (var x = 0; x < extent; x += cell)
            graphics.FillRectangle((x / cell + y / cell) % 2 == 0 ? light : dark, _drawBounds.X + x, _drawBounds.Y + y, cell, cell);
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(_image, _drawBounds);
        if (_inside)
        {
            var brushSize = (float)BrushSize * extent / Side;
            using var outline = new Pen(Color.FromArgb(100, 169, 247), 1.5f);
            graphics.DrawEllipse(outline, _cursor.X - brushSize / 2, _cursor.Y - brushSize / 2, brushSize, brushSize);
        }
        graphics.Restore(clip);
        using var border = new Pen(Color.FromArgb(105, 132, 161));
        graphics.DrawRectangle(border, _drawBounds);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !_drawBounds.Contains(e.Location)) return;
        if (_history.Count == UndoLimit) _history.RemoveFirst();
        _strokeSource = (int[])_pixels.Clone();
        _history.AddLast(_strokeSource);
        _drawing = true;
        Capture = true;
        _lastPoint = Map(e.Location);
        Stamp(_lastPoint);
        Upload();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _cursor = e.Location;
        _inside = _drawBounds.Contains(e.Location);
        if (_drawing && _inside)
        {
            var next = Map(e.Location);
            var steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(_lastPoint, next) / Math.Max(1, BrushSize * .19f)));
            for (var index = 1; index <= steps; index++)
                Stamp(Vector2.Lerp(_lastPoint, next, (float)index / steps));
            _lastPoint = next;
            Upload();
        }
        else Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) FinishStroke();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) FinishStroke();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _inside = false;
        Invalidate();
    }

    private void FinishStroke()
    {
        _drawing = false;
        _strokeSource = null;
        if (Capture) Capture = false;
    }

    private Vector2 Map(Point point) => new Vector2(point.X - _drawBounds.X, point.Y - _drawBounds.Y) * (Side / (float)_drawBounds.Width);

    private void Stamp(Vector2 point) => TerrainReliefBrush.Stamp(_pixels, _strokeSource!, Side, point, Math.Max(.75f, BrushSize * .5f), Strength, Gray, Mode);

    private void Upload()
    {
        var data = _image.LockBits(new Rectangle(0, 0, Side, Side), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var row = 0; row < Side; row++)
                Marshal.Copy(_pixels, row * Side, data.Scan0 + row * data.Stride, Side);
        }
        finally { _image.UnlockBits(data); }
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _image.Dispose();
        base.Dispose(disposing);
    }
}

internal static class TerrainReliefBrush
{
    internal static int Pack(float gray, float alpha)
    {
        var level = (int)MathF.Round(Math.Clamp(gray, 0, 1) * 255);
        var opacity = (int)MathF.Round(Math.Clamp(alpha, 0, 1) * 255);
        return (opacity << 24) | (level << 16) | (level << 8) | level;
    }

    internal static void Stamp(int[] pixels, int[] original, int side, Vector2 center, float radius,
        float strength, int gray, TerrainReliefBrushMode mode)
    {
        var startX = Math.Max(0, (int)MathF.Floor(center.X - radius));
        var startY = Math.Max(0, (int)MathF.Floor(center.Y - radius));
        var endX = Math.Min(side - 1, (int)MathF.Ceiling(center.X + radius));
        var endY = Math.Min(side - 1, (int)MathF.Ceiling(center.Y + radius));
        for (var y = startY; y <= endY; y++)
        for (var x = startX; x <= endX; x++)
        {
            var distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), center) / radius;
            if (distance >= 1) continue;
            var amount = strength * (1 - distance * distance);
            if (amount <= 0) continue;
            var index = y * side + x;
            var prior = pixels[index];
            var priorAlpha = (int)((uint)prior >> 24) / 255f;
            var priorGray = (prior & 255) / 255f;
            if (mode == TerrainReliefBrushMode.Erase)
            {
                pixels[index] = Pack(priorGray, priorAlpha * (1 - amount));
                continue;
            }
            if (mode == TerrainReliefBrushMode.Smooth)
            {
                var (smoothed, fill) = Smooth(original, side, x, y, Math.Max(1, (int)(radius * .24f)));
                pixels[index] = Pack(priorGray + (smoothed - priorGray) * amount, priorAlpha + (fill - priorAlpha) * amount);
                continue;
            }
            var target = mode == TerrainReliefBrushMode.Raise ? 1 : mode == TerrainReliefBrushMode.Lower ? 0 : gray / 255f;
            var alpha = amount + priorAlpha * (1 - amount);
            pixels[index] = Pack((target * amount + priorGray * priorAlpha * (1 - amount)) / alpha, alpha);
        }
    }

    private static (float Gray, float Alpha) Smooth(int[] pixels, int side, int x, int y, int step)
    {
        var gray = 0f;
        var alpha = 0f;
        for (var row = -1; row <= 1; row++)
        for (var column = -1; column <= 1; column++)
        {
            var pixel = pixels[Math.Clamp(y + row * step, 0, side - 1) * side + Math.Clamp(x + column * step, 0, side - 1)];
            var opacity = (int)((uint)pixel >> 24) / 255f;
            gray += (pixel & 255) / 255f * opacity;
            alpha += opacity;
        }
        return (alpha > 0 ? gray / alpha : .5f, alpha / 9);
    }
}

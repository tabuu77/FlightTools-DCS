using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FlightTools.Controls;

// A drag bar between two boxes. Put it in the gap column (or gap row) of a Grid and give it a Key.
// Drag it to resize the boxes on either side; double-click to put them back. Sizes are remembered per Key
// in %LOCALAPPDATA%\FlightTools\layout.json.
public sealed class FtSplitter : GridSplitter
{
    public string Key { get; set; } = "";

    private ColumnDefinition? _c1, _c2;
    private RowDefinition? _r1, _r2;
    private GridLength _o1, _o2;
    private bool _ready;

    private static readonly string File_ = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightTools", "layout.json");
    private static Dictionary<string, double[]>? _saved;

    public FtSplitter()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        ResizeBehavior = GridResizeBehavior.PreviousAndNext;
        Background = Brushes.Transparent;
        Focusable = false;
        Loaded += OnLoaded;
        DragCompleted += OnDragCompleted;
        MouseDoubleClick += OnDoubleClick;
    }

    private bool Rows => ResizeDirection == GridResizeDirection.Rows;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_ready || Parent is not Grid g) return;
        _ready = true;

        Cursor = Rows ? Cursors.SizeNS : Cursors.SizeWE;
        ToolTip ??= Rows ? "Drag to make these boxes taller or shorter. Double-click to reset."
                         : "Drag to make these boxes wider or narrower. Double-click to reset.";
        var grip = new Rectangle { Fill = new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x6E)), RadiusX = 1.5, RadiusY = 1.5,
                                   Width = Rows ? 40 : 3, Height = Rows ? 3 : 40, HorizontalAlignment = HorizontalAlignment.Center,
                                   VerticalAlignment = VerticalAlignment.Center };
        var t = new ControlTemplate(typeof(GridSplitter));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var gripF = new FrameworkElementFactory(typeof(Rectangle));
        gripF.SetValue(Shape.FillProperty, grip.Fill);
        gripF.SetValue(Rectangle.RadiusXProperty, 1.5);
        gripF.SetValue(Rectangle.RadiusYProperty, 1.5);
        gripF.SetValue(WidthProperty, grip.Width);
        gripF.SetValue(HeightProperty, grip.Height);
        border.AppendChild(gripF);
        t.VisualTree = border;
        Template = t;

        if (Rows)
        {
            int i = Grid.GetRow(this);
            if (i < 1 || i + 1 >= g.RowDefinitions.Count) return;
            _r1 = g.RowDefinitions[i - 1]; _r2 = g.RowDefinitions[i + 1];
            _o1 = _r1.Height; _o2 = _r2.Height;
        }
        else
        {
            int i = Grid.GetColumn(this);
            if (i < 1 || i + 1 >= g.ColumnDefinitions.Count) return;
            _c1 = g.ColumnDefinitions[i - 1]; _c2 = g.ColumnDefinitions[i + 1];
            _o1 = _c1.Width; _o2 = _c2.Width;
        }

        // Saved: [size1, unit1, size2, unit2] with unit 1 = pixels, 2 = star.
        if (Key.Length > 0 && Load().TryGetValue(Key, out var v) && v.Length == 4)
            Set(new GridLength(v[0], (GridUnitType)(int)v[1]), new GridLength(v[2], (GridUnitType)(int)v[3]));
    }

    private void Set(GridLength a, GridLength b)
    {
        if (a.IsAuto || b.IsAuto || a.Value <= 0 || b.Value <= 0 || a.Value > 5000 || b.Value > 5000) return;
        if (_c1 != null && _c2 != null) { _c1.Width = a; _c2.Width = b; }
        if (_r1 != null && _r2 != null) { _r1.Height = a; _r2.Height = b; }
    }

    private void OnDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (Key.Length == 0) return;
        GridLength a, b;
        if (_c1 != null && _c2 != null) { a = _c1.Width; b = _c2.Width; }
        else if (_r1 != null && _r2 != null) { a = _r1.Height; b = _r2.Height; }
        else return;
        var all = Load();
        all[Key] = new[] { a.Value, (double)(int)a.GridUnitType, b.Value, (double)(int)b.GridUnitType };
        Save(all);
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_c1 != null && _c2 != null) { _c1.Width = _o1; _c2.Width = _o2; }
        if (_r1 != null && _r2 != null) { _r1.Height = _o1; _r2.Height = _o2; }
        var all = Load();
        if (all.Remove(Key)) Save(all);
    }

    private static Dictionary<string, double[]> Load()
    {
        if (_saved != null) return _saved;
        try { _saved = File.Exists(File_) ? JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(File_)) : null; }
        catch (Exception) { _saved = null; }
        return _saved ??= new();
    }

    private static void Save(Dictionary<string, double[]> all)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File_)!);
            File.WriteAllText(File_, JsonSerializer.Serialize(all));
        }
        catch (Exception) { }
    }
}

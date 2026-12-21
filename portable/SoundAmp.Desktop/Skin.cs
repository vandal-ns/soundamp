using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SoundAmp.Core;

namespace SoundAmp.Desktop;

internal class Deck : Window
{
    protected static readonly IBrush Green = Brush.Parse("#5aff52"), Gold = Brush.Parse("#ffdc7a");
    protected static readonly IBrush Dim = Brush.Parse("#9babc2"), Night = Brush.Parse("#10121b");
    protected static TextBlock Text(string text, double size = 12, IBrush? color = null) => new()
    {
        Text = text, FontSize = size, Foreground = color ?? Green,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };
    protected static Button KeyButton(string text, Action action, string? hint = null, bool transport = false)
    {
        var b = new Button { Content = text };
        b.Click += (_, _) => action();
        if (hint != null) ToolTip.SetTip(b, hint);
        if (transport) b.Classes.Add("transport");
        return b;
    }
    protected static void Lit(Button b, bool value) => b.Classes.Set("on", value);
    protected static Grid Row(string sizes, params Control[] children)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(sizes) };
        for (int i = 0; i < children.Length; ++i) { Grid.SetColumn(children[i], i); row.Children.Add(children[i]); }
        return row;
    }
    protected static Grid Stack(string sizes, params Control[] children)
    {
        var col = new Grid { RowDefinitions = new RowDefinitions(sizes) };
        for (int i = 0; i < children.Length; ++i) { Grid.SetRow(children[i], i); col.Children.Add(children[i]); }
        return col;
    }
    protected static Border Well(Control c) => new()
    {
        Background = Brushes.Black, BorderBrush = Dim, BorderThickness = new Thickness(1),
        Padding = new Thickness(4, 1), Child = c, ClipToBounds = true
    };
    protected static string Time(double t) => $"{(int)t / 60:00}:{(int)t % 60:00}";
    readonly Border body = new();
    readonly Border grip = new() { Background = Dim, Width = 12, Height = 6, HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Bottom, Cursor = new Cursor(StandardCursorType.BottomRightCorner) };
    readonly bool primary;
    double normalHeight, minimum;
    public bool Folded { get; private set; }
    public double FullHeight => Folded ? normalHeight : Height;
    public string Id { get; }
    public event Action? Dismissed;

    public Deck(string id, string name, int w, int h, int minWidth, int minHeight)
    {
        Id = id;
        Title = name;
        primary = id == "player";
        Width = w; Height = h; MinWidth = minWidth; MinHeight = minHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = primary;
        var title = Text(name, 12, Dim);
        title.FontWeight = FontWeight.Bold;
        title.LetterSpacing = 3;
        title.Margin = new Thickness(9,0);
        var lines = new List<Border>();
        StackPanel Stripes()
        {
            var s = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 4; i++) { var b = new Border { Height = 1 }; s.Children.Add(b); lines.Add(b); }
            return s;
        }
        var heading = Row("*,Auto,*", Stripes(), title, Stripes());
        heading.Background = Brushes.Transparent;
        heading.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) Fold(); else BeginMoveDrag(e);
        };
        var collapse = KeyButton("–", () => { if (primary) WindowState = WindowState.Minimized; else Fold(); });
        var close = KeyButton("×", () => { if (primary) Close(); else Dismiss(); });
        close.Height = collapse.Height = 21;
        var top = Row("*,25,25", heading, collapse, close);
        var panel = Stack("26,*,6", top, body, grip);
        void Paint(bool active)
        {
            title.Foreground = active ? Gold : Dim;
            top.Background = Brush.Parse(active ? "#384571" : "#303449");
            foreach (var b in lines) b.Background = active ? Gold : Brush.Parse("#656e87");
        }
        Activated += (_, _) => Paint(true);
        Deactivated += (_, _) => Paint(false);
        Paint(false);
        grip.PointerPressed += (_, e) => { if (!Folded) BeginResizeDrag(WindowEdge.SouthEast, e); };
        Content = new Border { Child = panel, BorderThickness = new Thickness(1), BorderBrush = Dim, Padding = new Thickness(4,0) };
    }
    public void SetBody(Control c) => body.Child = c;
    public void Dismiss() { Hide(); Dismissed?.Invoke(); }
    void Fold()
    {
        if (!Folded) { normalHeight = Height; minimum = MinHeight; }
        Folded = !Folded;
        MinHeight = Folded ? 28 : minimum;
        body.IsVisible = grip.IsVisible = !Folded;
        Height = Folded ? 28 : normalHeight;
    }
}

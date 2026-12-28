using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool;

/// <summary>
/// Always-on-top boss HP window. It never takes focus (the game keeps its input) and can be dragged anywhere.
/// </summary>
public sealed class BossWindow : Window
{
    private const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);

    private readonly StackPanel _list = new();
    private readonly TextBlock _empty;
    private string _lastKey = "";
    private readonly ScaleTransform _scale;

    public bool ShowDetails { get; set; } = true;
    public bool ShowLimbs { get; set; } = true;
    /// <summary>"Bosses no damage" is on: protected bosses are labelled No Damage instead of No Death.</summary>
    public bool NoDamage { get; set; }

    public BossWindow(string title = "Boss HP", string empty = "No boss bar")
    {
        Title = title;
        WindowStyle = WindowStyle.None;
        // The height always fits the content; only the width is dragged (corner grip), which sets the text size.
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        MinWidth = 160;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        Width = 360;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _empty = new TextBlock { Text = empty, FontSize = 13 };
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        // No title line (Romain: the "Boss HP (drag to move...)" header wasted space); the hint is a tooltip now.
        ToolTip = title + ": drag to move, corner to resize";
        ToolTipService.SetInitialShowDelay(this, 1500);
        // Text scales with the window's width only; a taller window just shows more.
        var body = new StackPanel { Width = 316, Children = { _list } };
        _scale = new ScaleTransform(1, 1);
        body.LayoutTransform = _scale;
        _bg = new SolidColorBrush(WithAlpha(0x99));
        var frame = new Border
        {
            Background = _bg,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(12, 8, 12, 10),
            Child = body,
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "Line");
        var grip = new Thumb
        {
            Width = 14,
            Height = 14,
            Cursor = Cursors.SizeNWSE,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Template = GripTemplate(),
        };
        grip.DragDelta += (_, e) => SetWidth(Width + e.HorizontalChange);
        Content = new Grid { Children = { frame, grip } };
        SetWidth(Width);
        _list.Children.Add(_empty);

        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        };
    }

    private readonly SolidColorBrush _bg;

    /// <summary>Background opacity, 0.2 (see-through) to 1 (solid). Text stays fully readable.</summary>
    public double BackgroundOpacity
    {
        get => _bg.Color.A / 255.0;
        set => _bg.Color = WithAlpha((byte)Math.Round(Math.Clamp(value, 0.1, 1) * 255));
    }

    /// <summary>The scheme's window colour at this opacity.</summary>
    private static Color WithAlpha(byte alpha)
    {
        var c = ((SolidColorBrush)Res("Bg")).Color;
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }

    /// <summary>After a colour scheme change: the background now, the bars and texts at the next update.</summary>
    public void ApplyColors()
    {
        _bg.Color = WithAlpha(_bg.Color.A);
        _lastKey = "";
    }

    /// <summary>Sets the width and scales the text with it; the height follows the content by itself.</summary>
    public void SetWidth(double w)
    {
        w = Math.Clamp(w, MinWidth, 2000);
        Width = w;
        var k = Math.Max(0.4, (w - 26) / 316.0);
        _scale.ScaleX = _scale.ScaleY = k;
    }

    private static ControlTemplate GripTemplate()
    {
        // Three small diagonal dots, like a resize grip.
        var t = new ControlTemplate(typeof(Thumb));
        var g = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        g.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M12,2 L2,12 M12,6 L6,12 M12,10 L10,12"));
        g.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Muted");
        g.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.2);
        var bg = new FrameworkElementFactory(typeof(Border));
        bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bg.AppendChild(g);
        t.VisualTree = bg;
        return t;
    }

    /// <summary>Limb names by boss NpcName id and part id (the id stays with its limb across loads; checked in
    /// game by Romain).</summary>
    private static readonly Dictionary<(int NameId, int EventId), string> PartNames = new()
    {
        // Vicar Amelia
        [(502000, 2400)] = "Head",
        [(502000, 2401)] = "Right arm",
        [(502000, 2402)] = "Left arm",
        [(502000, 2403)] = "Right leg",
        [(502000, 2404)] = "Left leg",
        // Rom, the Vacuous Spider
        [(510000, 3200)] = "Head",
        [(510000, 3201)] = "Right side",
        [(510000, 3202)] = "Left side",
        // Rom in a chalice dungeon (Romain: no head limb, ids 2/3 are the flanks)
        [(510010, 2)] = "Right side",
        [(510010, 3)] = "Left side",
        // The One Reborn
        [(507000, 2800)] = "Control corpse",
        [(507000, 2801)] = "Right arm",
        [(507000, 2802)] = "Left arm",
        [(507000, 2803)] = "Tail",
        [(507000, 2804)] = "Left leg",
        [(507000, 2805)] = "Right leg",
        [(507000, 2806)] = "Main body",
        // Darkbeast Paarl
        [(508000, 2300)] = "Head",
        [(508000, 2301)] = "Right arm",
        [(508000, 2302)] = "Left arm",
        [(508000, 2303)] = "Right leg",
        [(508000, 2304)] = "Left leg",
        // Amygdala
        [(512000, 3300)] = "Head",
        [(512000, 3301)] = "Front left arm",
        [(512000, 3302)] = "Middle left arm",
        [(512000, 3303)] = "Back left arm",
        [(512000, 3304)] = "Front right arm",
        [(512000, 3305)] = "Middle forward right arm",
        [(512000, 3306)] = "Back right arm",
        [(512000, 3307)] = "Middle backward right arm",
        [(512000, 3308)] = "Tail",
        [(512000, 3309)] = "Left leg",
        [(512000, 3310)] = "Right leg",
        // Ebrietas, Daughter of the Cosmos
        [(251000, 2420)] = "Head",
        [(251000, 2421)] = "Right arm",
        [(251000, 2422)] = "Left arm",
        [(251000, 2423)] = "Right leg",
        [(251000, 2424)] = "Left leg",
        // Cleric Beast
        [(500000, 2410)] = "Head",
        [(500000, 2411)] = "Right arm",
        [(500000, 2412)] = "Left arm",
        [(500000, 2413)] = "Right leg",
        [(500000, 2414)] = "Left leg",
        // Ludwig, the Holy Blade (phase 1)
        [(451000, 3400)] = "Head",
        [(451000, 3401)] = "Left limbs",
        [(451000, 3402)] = "Right limbs",
        // Laurence, the First Vicar (phase 1)
        [(450000, 3450)] = "Head",
        [(450000, 3451)] = "Right arm",
        [(450000, 3452)] = "Left arm",
        [(450000, 3453)] = "Right leg",
        [(450000, 3454)] = "Left leg",
        // Moon Presence (ids checked by Romain)
        [(540000, 5)] = "Head",
        [(540000, 6)] = "Right arm",
        [(540000, 7)] = "Left arm",
        [(540000, 8)] = "Right leg",
        [(540000, 9)] = "Left leg",
        // Watchdog of the Old Lords (ids checked by Romain)
        [(501000, 1)] = "Head",
        [(501000, 2)] = "Front right leg",
        [(501000, 3)] = "Front left leg",
        [(501000, 4)] = "Back right leg",
        [(501000, 5)] = "Back left leg",
        // Amygdala in a chalice dungeon (ids checked by Romain)
        [(512010, 1)] = "Head",
        [(512010, 3)] = "Tail",
        [(512010, 4)] = "Front left arm",
        [(512010, 5)] = "Front right arm",
        [(512010, 6)] = "Middle left arm",
        [(512010, 7)] = "Middle forward right arm",
        [(512010, 8)] = "Back left arm",
        [(512010, 9)] = "Back right arm",
        [(512010, 10)] = "Middle backward right arm",
        [(512010, 11)] = "Left leg",
        [(512010, 12)] = "Right leg",
        // Abhorrent Beast (ids checked by Romain)
        [(504000, 1)] = "Head",
        [(504000, 2)] = "Right arm",
        [(504000, 3)] = "Left arm",
        [(504000, 4)] = "Right leg",
        [(504000, 5)] = "Left leg",
        [(504010, 1)] = "Head",
        [(504010, 2)] = "Right arm",
        [(504010, 3)] = "Left arm",
        [(504010, 4)] = "Right leg",
        [(504010, 5)] = "Left leg",
        // Ebrietas in a chalice dungeon (ids checked by Romain)
        [(251010, 1)] = "Head",
        [(251010, 2)] = "Right arm",
        [(251010, 3)] = "Left arm",
        [(251010, 4)] = "Right leg",
        [(251010, 5)] = "Left leg",
        // Loran Darkbeast, chalice Paarl (ids checked by Romain)
        [(508010, 1)] = "Head",
        [(508010, 2)] = "Right arm",
        [(508010, 3)] = "Left arm",
        [(508010, 4)] = "Right leg",
        [(508010, 5)] = "Left leg",
        // Undead Giant (Lower Pthumeru; ids checked by Romain)
        [(313000, 1)] = "Head",
        [(313000, 2)] = "Right arm",
        [(313000, 3)] = "Left arm",
        [(313000, 4)] = "Right leg",
        [(313000, 5)] = "Left leg",
        [(313000, 7)] = "Tumor",
        // Bloodletting Beast (ids checked by Romain)
        [(509000, 1)] = "Head",
        [(509000, 2)] = "Right arm",
        [(509000, 3)] = "Left arm",
        [(509000, 4)] = "Right leg",
        [(509000, 5)] = "Left leg",
    };

    /// <summary>Chalice versions that share their story counterpart's limbs (Romain): Loran Darkbeast, Amygdala, Ebrietas.</summary>
    private static readonly Dictionary<int, int> SameLimbsAs = new() { [509010] = 509000 };

    private static bool TryPart(int nameId, int eventId, out string name) =>
        PartNames.TryGetValue((nameId, eventId), out name!)
        || (SameLimbsAs.TryGetValue(nameId, out var story) && PartNames.TryGetValue((story, eventId), out name!));

    public static bool KnownPart(int nameId, int eventId) => TryPart(nameId, eventId, out _);

    /// <summary>Bosses whose changing parts aren't real limbs (Romain: Maneater Boar's guessed limbs are fake): no guessed bars.</summary>
    /// Matched by family (name id / 1000) so chalice variants count too (Romain: Hintertomb Blood-starved Beast).
    private static readonly HashSet<int> NoGuessedLimbs = [1, 106, 127, 209, 305];
    public static bool GuessLimbs(int nameId) => !NoGuessedLimbs.Contains(nameId / 1000);

    // A limb named for another phase of the same boss (Ludwig 451000 vs 451005): hide it in this phase.
    public static bool PartOfOtherPhase(int nameId, int eventId) =>
        !KnownPart(nameId, eventId) && PartNames.Keys.Any(k => k.Item2 == eventId && k.Item1 != nameId && k.Item1 / 100 == nameId / 100);

    private static string PartName(int nameId, int eventId, int n) =>
        TryPart(nameId, eventId, out var name) ? name : $"Part {n}";

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public void Update(IReadOnlyList<BossInfo> bosses)
    {
        // Rebuild only when something shown changed.
        var key = string.Join("|", bosses.Select(b =>
            $"{b.NameId}:{b.Hp}:{b.MaxHp}:{b.CantDie}:{b.Poise:F0}:{b.MaxPoise:F0}:{string.Join(",", b.Gauges.Select(g => g.Current + "/" + g.Limit))}:{string.Join(",", b.Parts.Select(p => p.Hp + "/" + p.MaxHp + p.Broken))}"))
            + ShowDetails + ShowLimbs;
        if (key == _lastKey) return;
        _lastKey = key;

        _list.Children.Clear();
        if (bosses.Count == 0) { _list.Children.Add(_empty); return; }

        // Same order as on the game's screen: Bar 1 is the top bar.
        var barNo = 0;
        foreach (var b in bosses)
        {
            barNo++;
            var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            var name = (bosses.Count > 1 ? $"Bar {barNo}: " : "") + b.Name + (b.CantDie ? (NoDamage ? "  (No Damage)" : "  (No Death)") : "");
            panel.Children.Add(new TextBlock { Text = name, Foreground = Res("Fg"), FontSize = 14, FontWeight = FontWeights.SemiBold });

            var frac = b.MaxHp > 0 ? Math.Clamp((double)b.Hp / b.MaxHp, 0, 1) : 0;
            var bar = new Grid { Height = 18, Margin = new Thickness(0, 3, 0, 0) };
            bar.Children.Add(new Border { Background = Res("Panel"), BorderBrush = Res("Line"), BorderThickness = new Thickness(1) });
            bar.Children.Add(new Border
            {
                Background = Res("HpBar"),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 314 * frac, // body is 316 wide; the Viewbox scales it
                Margin = new Thickness(1),
            });
            bar.Children.Add(new TextBlock
            {
                Text = $"{b.Hp} / {b.MaxHp}  ({frac:P1})",
                Foreground = Brushes.White,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            panel.Children.Add(bar);

            if (ShowDetails)
            {
                if (b.MaxPoise > 0 || b.Poise > 0)
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"Poise {b.Poise:F0} / {b.MaxPoise:F0}" + (b.PoiseTimer > 0 ? $"  (back in {b.PoiseTimer:F1} s)" : ""),
                        Foreground = Res("Muted"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0),
                    });
                // Two columns. The game counts each resistance down from its limit; shown here as buildup / limit.
                var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 0) };
                foreach (var g in b.Gauges)
                {
                    var immune = g.Limit >= 999;
                    var built = Math.Clamp(g.Limit - g.Current, 0, Math.Max(g.Limit, 0));
                    grid.Children.Add(new TextBlock
                    {
                        Text = immune ? $"{g.Name}: immune" : $"{g.Name} {built}/{g.Limit}",
                        Foreground = built > 0 && !immune ? Res("Accent") : Res("Muted"),
                        FontSize = 12,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    });
                }
                panel.Children.Add(grid);
            }
            // Breakable parts (limbs, head...): each has its own HP; it breaks when that reaches 0.
            if (ShowLimbs && b.Parts.Length > 0)
            {
                // Sorted by part id, which stays with its limb, so the order doesn't move after a heal or a reload.
                var n = 0;
                foreach (var p in b.Parts.OrderBy(x => x.EventId))
                {
                    n++;
                    var pf = p.Broken ? 1 : p.MaxHp > 0 ? Math.Clamp((double)p.Hp / p.MaxHp, 0, 1) : 0;
                    var row = new Grid { Height = 14, Margin = new Thickness(0, 3, 0, 0) };
                    row.Children.Add(new Border { Background = Res("Panel"), BorderBrush = Res("Line"), BorderThickness = new Thickness(1) });
                    row.Children.Add(new Border
                    {
                        Background = p.Broken ? Res("Muted") : Res("Accent"),
                        Opacity = 0.7,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Width = 314 * pf,
                        Margin = new Thickness(1),
                    });
                    row.Children.Add(new TextBlock
                    {
                        // The id only helps naming parts the tool doesn't know yet.
                        Text = (p.Broken ? $"{PartName(b.NameId, p.EventId, n)}: broken" : $"{PartName(b.NameId, p.EventId, n)}: {p.Hp} / {p.MaxHp}")
                            + (KnownPart(b.NameId, p.EventId) ? "" : $"  (id {p.EventId})"),
                        Foreground = Brushes.White,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    });
                    panel.Children.Add(row);
                }
            }
            _list.Children.Add(panel);
        }
    }
}

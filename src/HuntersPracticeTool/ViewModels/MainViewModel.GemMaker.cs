using System.Collections.ObjectModel;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>One effect line of the Gem maker: an effect type, then one of the values the game defines for it.</summary>
public sealed class GemEffectSlot : ViewModelBase
{
    public const string None = "(none)";
    private readonly Action _changed;
    private string? _type;
    private GemEffectValue? _value;

    public GemEffectSlot(string title, Action changed) { Title = title; _changed = changed; }

    public string Title { get; }
    public ObservableCollection<string> Types { get; } = new();
    public ObservableCollection<GemEffectValue> Values { get; } = new();

    public string? Type
    {
        get => _type;
        set
        {
            if (!Set(ref _type, value)) return;
            var keep = _value;
            Values.Clear();
            foreach (var v in GemCatalog.Effects.Where(e => e.Type == value)) Values.Add(v);
            // Keep a similar strength when the type changes: the same position in the list, else the strongest.
            Value = keep is not null && Values.FirstOrDefault(v => v.Value == keep.Value) is { } same ? same : Values.LastOrDefault();
            _changed();
        }
    }

    public GemEffectValue? Value
    {
        get => _value;
        set { if (Set(ref _value, value)) _changed(); }
    }

    public GemEffectValue? Chosen => _type is null or None ? null : _value;
}

/// <summary>
/// Gem maker: a weapon gem with a shape and up to three effects, each one of the values the game itself defines for that
/// effect (GemeffectParam), so nothing goes past the game's own limits (Romain). Two effects of the same exclusive group
/// (for example two kinds of "Physical ATK UP") can't be combined, as in the game; the first effect can't be a negative one.
/// </summary>
public sealed partial class MainViewModel
{
    public static IReadOnlyList<string> GemShapes { get; } = ["Radial", "Triangle", "Waning", "Circle", "Droplet"];
    private static readonly int[] ShapeMasks = [GemCatalog.Radial, GemCatalog.Triangle, GemCatalog.Waning, GemCatalog.Circle, GemCatalog.Droplet];
    private int _gemShape;
    private bool _updatingSlots;

    public int GemShape { get => _gemShape; set => Set(ref _gemShape, Math.Clamp(value, 0, GemShapes.Count - 1)); }
    public ObservableCollection<GemEffectSlot> GemSlots { get; } = new();
    public RelayCommand MakeGemCommand { get; private set; } = null!;
    public bool IsGemMaker => _itemGroup == GroupMaker;
    public bool IsItemList => !IsGemMaker;

    private static readonly string[] AllTypes = GemCatalog.Effects.Select(e => e.Type).Distinct().OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToArray();
    private static readonly HashSet<string> NegativeTypes = GemCatalog.Effects.Where(e => e.Negative).Select(e => e.Type).ToHashSet();
    private static readonly Dictionary<string, int> TypeGroup = GemCatalog.Effects.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().ExclusiveGroup);

    private void InitGemMaker()
    {
        GemSlots.Add(new GemEffectSlot("Effect 1", UpdateGemSlots));
        GemSlots.Add(new GemEffectSlot("Effect 2", UpdateGemSlots));
        GemSlots.Add(new GemEffectSlot("Effect 3", UpdateGemSlots));
        MakeGemCommand = new RelayCommand(() => _ = MakeGemAsync(), () => IsAttached && !_giving && GemSlots[0].Chosen is not null);
        UpdateGemSlots();
        GemSlots[0].Type = AllTypes.Contains("Physical ATK UP") ? "Physical ATK UP" : AllTypes.FirstOrDefault();
        GemSlots[1].Type = GemEffectSlot.None;
        GemSlots[2].Type = GemEffectSlot.None;
    }

    /// <summary>Rebuilds each line's type list: no type of an exclusive group used on another line, no negative first effect.</summary>
    private void UpdateGemSlots()
    {
        if (_updatingSlots || GemSlots.Count < 3) return;
        _updatingSlots = true;
        try
        {
            for (var i = 0; i < GemSlots.Count; i++)
            {
                var slot = GemSlots[i];
                var taken = GemSlots.Where((s, k) => k != i && s.Type is { } t && t != GemEffectSlot.None && TypeGroup.ContainsKey(t))
                    .Select(s => TypeGroup[s.Type!]).ToHashSet();
                var wanted = (i == 0 ? [] : new[] { GemEffectSlot.None })
                    .Concat(AllTypes.Where(t => !taken.Contains(TypeGroup[t]) && (i > 0 || !NegativeTypes.Contains(t)))).ToList();
                if (!slot.Types.SequenceEqual(wanted))
                {
                    var current = slot.Type;
                    slot.Types.Clear();
                    foreach (var t in wanted) slot.Types.Add(t);
                    // WPF clears the selection when the list is rebuilt: put it back (or drop it if no longer allowed).
                    var keep = current is not null && wanted.Contains(current) ? current : wanted.FirstOrDefault();
                    slot.Type = null;
                    slot.Type = keep;
                }
            }
        }
        finally { _updatingSlots = false; }
        OnPropertyChanged(nameof(GemSummary));
    }

    public string GemSummary
    {
        get
        {
            var chosen = GemSlots.Select(s => s.Chosen).OfType<GemEffectValue>().ToList();
            return chosen.Count == 0 ? "Pick at least one effect." : $"{GemShapes[_gemShape]} gem: " + string.Join(" / ", chosen.Select(c => c.Text));
        }
    }

    private async Task MakeGemAsync()
    {
        var chosen = GemSlots.Select(s => s.Chosen).OfType<GemEffectValue>().ToList();
        if (!IsAttached || _giving || chosen.Count == 0) return;
        _giving = true;
        try
        {
            ItemStatus = "Making the gem...";
            var error = await _items.GiveGemAsync(GemCatalog.MakerGenId, ShapeMasks[_gemShape], chosen.Select(c => c.Id).ToList());
            ItemStatus = error ?? "Gave " + GemSummary.Replace(" gem: ", " gem (") + ").";
            LastAction = ItemStatus;
        }
        finally { _giving = false; }
    }
}

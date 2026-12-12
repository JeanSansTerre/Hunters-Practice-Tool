using System.Collections.ObjectModel;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>Items tab: give any item (consumables, weapons, armor) through the game's own inventory function.</summary>
public sealed partial class MainViewModel
{
    private ItemSpawner _items = null!;
    private Dictionary<ItemCategory, List<ItemEntry>> _catalog = new();
    private ItemCategory _itemCategory = ItemCategory.Consumable;
    private string _itemSearch = "";
    private ItemEntry? _selectedItem;
    private int _itemCount = 1, _itemLevel;
    private string _itemStatus = "";
    private bool _giving;

    public static IReadOnlyList<ItemCategory> ItemCategories { get; } = [ItemCategory.Consumable, ItemCategory.Weapon, ItemCategory.Armor, ItemCategory.Gem];

    // The tabs shown: the game's goods are split like its own inventory menus (Romain: key items and runes apart).
    public static IReadOnlyList<string> ItemGroups { get; } =
        ["Consumables", "Materials", "Hunter tools", "Key items", "Caryll runes", "Blood gems", "Gem maker", "Weapons", "Firearms", "Armor"];
    private const int GroupConsumables = 0, GroupMaterials = 1, GroupTools = 2, GroupKey = 3, GroupRunes = 4, GroupGems = 5,
        GroupMaker = 6, GroupWeapons = 7, GroupFirearms = 8, GroupArmor = 9, GroupHidden = -1;

    // From Fextralife's Hunter Tools and Firearms pages (Romain's pick).
    private static readonly HashSet<int> HunterTools = [1310, 2000, 2010, 2020, 2050, 2060, 2070, 2080, 2110, 2120, 2130, 2140];
    private static readonly HashSet<int> Firearms =
    [
        6000000, 6100000, 14000000, 14100000, 14200000, 15000000, 18000000, 18100000, 19000000, 19100000,
        20000000, 20100000, 33000000, 34000000, 35000000, 36000000,
    ];
    private int _itemGroup;

    private static int GroupOf(ItemEntry e) => e.Category switch
    {
        ItemCategory.Weapon => Firearms.Contains(e.Id) ? GroupFirearms : GroupWeapons,
        ItemCategory.Armor => GroupArmor,
        ItemCategory.Gem => GemsById.TryGetValue(e.Id, out var g) && g.IsRune ? GroupRunes : GroupGems,
        _ => e.Id switch
        {
            _ when HunterTools.Contains(e.Id) => GroupTools,
            >= 1600 and < 1650 => GroupHidden,                   // rune items: cut content; runes are body gems (Romain)
            >= 3000 and < 4000 => GroupMaterials,                // blood stones
            >= 7000 and < 7300 => GroupMaterials,                // ritual materials
            >= 1650 and < 1700 => GroupHidden,                   // petrified blood gems: cut content (Romain)
            111 or 120 or 130 or 131 or 700 => GroupKey,        // Silencing Blank, Notebook, Vileblood Register, League Staff, Tiny Music Box                // Notebook, Vileblood Register, League Staff, Tiny Music Box
            >= 200 and < 300 => GroupKey,                        // bells
            >= 4000 and < 5000 => GroupKey,                      // keys, workshop tools, badges, quest items, messenger hats
            >= 6100 and < 6600 => GroupKey,                      // chalices
            _ => GroupConsumables,
        },
    };

    private static ItemCategory CategoryOfGroup(int g) => g switch
    {
        GroupWeapons or GroupFirearms => ItemCategory.Weapon,
        GroupArmor => ItemCategory.Armor,
        GroupRunes or GroupGems or GroupMaker => ItemCategory.Gem,
        _ => ItemCategory.Consumable,
    };

    public int ItemGroup
    {
        get => _itemGroup;
        set
        {
            if (!Set(ref _itemGroup, Math.Clamp(value, 0, ItemGroups.Count - 1))) return;
            _itemCategory = CategoryOfGroup(_itemGroup);
            FilterItems();
            OnPropertyChanged(nameof(IsWeapon));
            OnPropertyChanged(nameof(IsGemMaker));
            OnPropertyChanged(nameof(IsItemList));
        }
    }

    // Weapon variants: Uncanny = id + 10000, Lost = id + 20000 (Chikage 2000000, Uncanny 2010000, Lost 2020000).
    // The list shows each weapon once; the variant is picked apart (Romain).
    public static IReadOnlyList<string> WeaponVariants { get; } = ["Normal", "Lost", "Uncanny"];
    private int _weaponVariant;
    public int WeaponVariant { get => _weaponVariant; set => Set(ref _weaponVariant, Math.Clamp(value, 0, 2)); }
    private static int VariantOffset(int variant) => variant switch { 1 => 20000, 2 => 10000, _ => 0 };
    private HashSet<int> _weaponIds = new();
    private bool HasVariants(ItemEntry? e) =>
        e is { Category: ItemCategory.Weapon } && (_weaponIds.Contains(e.Id + 10000) || _weaponIds.Contains(e.Id + 20000));
    public bool ShowVariants => HasVariants(_selectedItem);

    // Goods the list leaves out (Romain): Hunter's Mark, Blood Bullets (own button), Coldblood Flowerbud (1)/(2),
    // Coldblood Flower Bulb (6), the second Blooming Coldblood Flower, Ritual Vestige (6) and Perfect Ritual Vestige.
    private static readonly HashSet<int> HiddenGoods = [100, 901, 1020, 7025, 7026, 7005, 7006, 7010, 7011, 7015, 7016, 7101, 7102, 7111, 7112];

    /// <summary>A weapon row the list leaves out: bare fists, and the Uncanny/Lost copies of a listed weapon.</summary>
    private bool HiddenWeapon(ItemEntry e) =>
        GroupOf(e) == GroupHidden ||
        (e.Category == ItemCategory.Consumable && HiddenGoods.Contains(e.Id)) ||
        (e.Category == ItemCategory.Weapon
        && (e.Id == 1000000 || ((e.Id / 10000) % 10 is 1 or 2 && _weaponIds.Contains(e.Id - (e.Id / 10000) % 10 * 10000))));
    public ObservableCollection<ItemEntry> ItemList { get; } = new();
    public RelayCommand GiveItemCommand { get; private set; } = null!;
    public RelayCommand PickGameFolderCommand { get; private set; } = null!;
    public RelayCommand ClearItemSearchCommand { get; private set; } = null!;
    public RelayCommand GiveBloodBulletsCommand { get; private set; } = null!;

    private async Task GiveBloodBulletsAsync()
    {
        if (!IsAttached || _giving) return;
        _giving = true;
        try
        {
            var error = await _items.GiveAsync(ItemCategory.Consumable, 901, 5);
            PlayerToolStatus = error ?? "Gave 5 x Blood Bullets.";
            LastAction = PlayerToolStatus;
        }
        finally { _giving = false; }
    }
    public string GameFolderText => Settings.GameFolder ?? "not set";

    private void PickGameFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the game folder (CUSA03173, the one with dvdroot_ps4 inside)" };
        if (Settings.GameFolder is not null) dlg.InitialDirectory = Settings.GameFolder;
        if (dlg.ShowDialog() != true) return;
        Settings.GameFolder = dlg.FolderName;
        Settings.Save();
        OnPropertyChanged(nameof(GameFolderText));
        ReloadItemCatalog();
    }
    public string ItemNamesSource => ItemCatalog.Source;

    private void InitItems()
    {
        _items = new ItemSpawner(_game);
        GiveItemCommand = new RelayCommand(() => _ = GiveItemAsync(), () => IsAttached && SelectedItem is not null && !_giving);
        PickGameFolderCommand = new RelayCommand(PickGameFolder);
        ClearItemSearchCommand = new RelayCommand(() => ItemSearch = "");
        GiveBloodBulletsCommand = new RelayCommand(() => _ = GiveBloodBulletsAsync(), () => IsAttached && !_giving);
        HotkeyActions.Add(new HotkeyActionViewModel("GiveBloodBullets", "Give 5 Blood Bullets", () => _ = GiveBloodBulletsAsync()));
        HotkeyActions.Add(new HotkeyActionViewModel("GiveItem", "Give the selected item", () => _ = GiveItemAsync()));
        ReloadItemCatalog();
        InitGemMaker();
        InitPlayerTools();
    }

    public void ReloadItemCatalog()
    {
        // Built-in names only: the game folder isn't needed to give items (Romain asked to drop that row).
        _catalog = ItemCatalog.Load(null);
        // Caryll Rune: "Moon" -> Moon (the tab already says they're runes; Romain).
        if (_catalog.TryGetValue(ItemCategory.Consumable, out var goods))
            _catalog[ItemCategory.Consumable] = goods.Select(e => e.Name.StartsWith("Caryll Rune:", StringComparison.OrdinalIgnoreCase)
                ? e with { Name = e.Name["Caryll Rune:".Length..].Trim().Trim('"', '“', '”').Trim() } : e).ToList();
        // Blood gems "Name: effects"; runes "Name: effect" (the game's names and effect text).
        // Oath runes (GemGen 200000-200050) first, marked, so they're easy to find (Romain).
        static bool Oath(GemEntry g) => g.IsRune && g.GenId is >= 200000 and < 210000;
        _catalog[ItemCategory.Gem] = GemCatalog.Runes.Where(Oath).Concat(GemCatalog.Runes.Where(g => !Oath(g))).Concat(GemCatalog.FixedGems)
            .Select(g => new ItemEntry(ItemCategory.Gem, g.GenId, Oath(g) ? $"{g.Name} (oath rune): {g.EffectText}" : $"{g.Name}: {g.EffectText}")).ToList();
        _weaponIds = _catalog.TryGetValue(ItemCategory.Weapon, out var w) ? w.Select(e => e.Id).ToHashSet() : new();
        OnPropertyChanged(nameof(ItemNamesSource));
        FilterItems();
    }

    // The upgrade box follows the selected item (a search can list any category).
    public bool IsWeapon => (_selectedItem?.Category ?? _itemCategory) == ItemCategory.Weapon;

    public string ItemSearch
    {
        get => _itemSearch;
        set { if (Set(ref _itemSearch, value)) FilterItems(); }
    }

    public ItemEntry? SelectedItem
    {
        get => _selectedItem;
        set { if (Set(ref _selectedItem, value)) { OnPropertyChanged(nameof(IsWeapon)); OnPropertyChanged(nameof(ShowVariants)); } }
    }
    public int ItemCount { get => _itemCount; set => Set(ref _itemCount, Math.Clamp(value, 1, 999)); }
    public int ItemLevel { get => _itemLevel; set => Set(ref _itemLevel, Math.Clamp(value, 0, 10)); }
    public string ItemStatus { get => _itemStatus; private set => Set(ref _itemStatus, value); }

    public void StepItemCount(int d) => ItemCount += d;
    public void StepItemLevel(int d) => ItemLevel += d;

    private void FilterItems()
    {
        ItemList.Clear();
        var all = _catalog.TryGetValue(_itemCategory, out var full) ? full : [];
        var list = all.Where(e => GroupOf(e) == _itemGroup).ToList();
        // Weapons, firearms, armor and hunter tools alphabetically (Romain); other goods keep the game's order.
        if (_itemGroup is GroupWeapons or GroupFirearms or GroupArmor or GroupTools)
            list = list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var q = _itemSearch.Trim();
        var number = int.TryParse(q, out _);
        if (q.Length > 0 && !number)
        {
            // A name search looks in every category (Romain), the current one first.
            var matches = ItemCategories.SelectMany(c => _catalog.TryGetValue(c, out var l) ? l : [])
                .Where(e => !HiddenWeapon(e) && e.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => GroupOf(e) == _itemGroup ? 0 : 1);
            foreach (var e in matches) ItemList.Add(e);
        }
        else
            // Empty: this tab's items. A number: ids of this game category that contain it (any tab).
            foreach (var e in q.Length == 0 ? list : all)
                if (q.Length == 0 ? !HiddenWeapon(e) : e.Id.ToString().Contains(q))
                    ItemList.Add(e);
        // A typed number that isn't in the list can still be given (not for gems: they need a recipe).
        if (_itemCategory != ItemCategory.Gem && int.TryParse(q, out var id) && id > 0 && !all.Any(e => e.Id == id))
            ItemList.Insert(0, new ItemEntry(_itemCategory, id, "Item id " + id));
        if (SelectedItem is null || !ItemList.Contains(SelectedItem)) SelectedItem = ItemList.FirstOrDefault();
    }

    private async Task GiveItemAsync()
    {
        var item = SelectedItem;
        if (!IsAttached || item is null || _giving) return;
        _giving = true;
        try
        {
            if (item.Category == ItemCategory.Gem)
            {
                if (!GemsById.TryGetValue(item.Id, out var gem)) return;
                var times = gem.IsRune ? 1 : Math.Min(_itemCount, 10);
                ItemStatus = $"Giving {gem.Name}...";
                string? err = null;
                for (var i = 0; i < times && err is null; i++) err = await _items.GiveGemAsync(gem.GenId, gem.ShapeMask, gem.Effects);
                ItemStatus = err ?? (times > 1 ? $"Gave {times} x {gem.Name}." : $"Gave {gem.Name} ({gem.EffectText}).");
                LastAction = ItemStatus;
                return;
            }
            var variant = HasVariants(item) && _weaponIds.Contains(item.Id + VariantOffset(_weaponVariant)) ? VariantOffset(_weaponVariant) : 0;
            var name = variant == 0 ? item.Name
                : _catalog[ItemCategory.Weapon].FirstOrDefault(e => e.Id == item.Id + variant)?.Name ?? $"{WeaponVariants[_weaponVariant]} {item.Name}";
            var id = item.Category == ItemCategory.Weapon ? item.Id + variant + _itemLevel * 100 : item.Id;
            // Key items are one of a kind (Romain: only one Silencing Blank).
            var count = GroupOf(item) is GroupKey or GroupTools ? 1 : item.Category == ItemCategory.Consumable ? _itemCount : Math.Min(_itemCount, 10);
            ItemStatus = $"Giving {count} x {name}...";
            var error = await _items.GiveAsync(item.Category, id, count);
            // Weapons the game hands out this way come with their gem slots closed: open the ones the level allows.
            var slots = error is null && item.Category == ItemCategory.Weapon && _itemLevel > 0 ? _items.OpenAllWeaponSlots() : 0;
            ItemStatus = error ?? $"Gave {count} x {name}" + (item.Category == ItemCategory.Weapon && _itemLevel > 0 ? $" +{_itemLevel}" : "")
                + (slots > 0 ? $", {slots} gem slot(s) opened" : "") + ".";
            LastAction = ItemStatus;
        }
        finally { _giving = false; }
    }

    private static readonly Dictionary<int, GemEntry> GemsById =
        GemCatalog.Runes.Concat(GemCatalog.FixedGems).GroupBy(g => g.GenId).ToDictionary(x => x.Key, x => x.First());

    private void DetachItems() => _items.Reset();

    private void DisposeItems() => _items.Uninstall();
}

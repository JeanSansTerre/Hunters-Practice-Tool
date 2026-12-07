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

    public static IReadOnlyList<ItemCategory> ItemCategories { get; } = [ItemCategory.Consumable, ItemCategory.Weapon, ItemCategory.Armor];
    public ObservableCollection<ItemEntry> ItemList { get; } = new();
    public RelayCommand GiveItemCommand { get; private set; } = null!;
    public RelayCommand PickGameFolderCommand { get; private set; } = null!;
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
        HotkeyActions.Add(new HotkeyActionViewModel("GiveItem", "Give the selected item", () => _ = GiveItemAsync()));
        ReloadItemCatalog();
    }

    public void ReloadItemCatalog()
    {
        _catalog = ItemCatalog.Load(Settings.GameFolder);
        OnPropertyChanged(nameof(ItemNamesSource));
        FilterItems();
    }

    public ItemCategory ItemCategory
    {
        get => _itemCategory;
        set { if (Set(ref _itemCategory, value)) { FilterItems(); OnPropertyChanged(nameof(IsWeapon)); } }
    }

    public bool IsWeapon => _itemCategory == ItemCategory.Weapon;

    public string ItemSearch
    {
        get => _itemSearch;
        set { if (Set(ref _itemSearch, value)) FilterItems(); }
    }

    public ItemEntry? SelectedItem { get => _selectedItem; set => Set(ref _selectedItem, value); }
    public int ItemCount { get => _itemCount; set => Set(ref _itemCount, Math.Clamp(value, 1, 999)); }
    public int ItemLevel { get => _itemLevel; set => Set(ref _itemLevel, Math.Clamp(value, 0, 10)); }
    public string ItemStatus { get => _itemStatus; private set => Set(ref _itemStatus, value); }

    public void StepItemCount(int d) => ItemCount += d;
    public void StepItemLevel(int d) => ItemLevel += d;

    private void FilterItems()
    {
        ItemList.Clear();
        if (!_catalog.TryGetValue(_itemCategory, out var list)) return;
        var q = _itemSearch.Trim();
        foreach (var e in list)
            if (q.Length == 0 || e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Id.ToString().Contains(q))
                ItemList.Add(e);
        // A typed number that isn't in the list can still be given.
        if (int.TryParse(q, out var id) && id > 0 && !list.Any(e => e.Id == id))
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
            var id = item.Category == ItemCategory.Weapon ? item.Id + _itemLevel * 100 : item.Id;
            var count = item.Category == ItemCategory.Consumable ? _itemCount : Math.Min(_itemCount, 10);
            ItemStatus = $"Giving {count} x {item.Name}...";
            var error = await _items.GiveAsync(item.Category, id, count);
            ItemStatus = error ?? $"Gave {count} x {item.Name}" + (item.Category == ItemCategory.Weapon && _itemLevel > 0 ? $" +{_itemLevel}" : "")
                + ".";
            LastAction = ItemStatus;
        }
        finally { _giving = false; }
    }

    private void DetachItems() => _items.Reset();

    private void DisposeItems() => _items.Uninstall();
}

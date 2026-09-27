using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using ShouTech.App.Localization;
using ShouTech.App.Services;

namespace ShouTech.App.Views;

// ====================================================================
//  MatUnitRow — one row in the Units & Prices grid
// ====================================================================
public sealed class MatUnitRow : INotifyPropertyChanged
{
    private int _lineNo;
    private string _unitName = "";
    private decimal? _factor;
    private decimal? _priceSale, _pricePurchase, _priceWholesale, _priceRetail,
                     _priceSpecial, _priceExport, _priceDistributor;
    private string _barcode = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public int LineNo
    {
        get => _lineNo;
        set { if (_lineNo == value) return; _lineNo = value; Notify(nameof(LineNo)); }
    }

    public string UnitName
    {
        get => _unitName;
        set { var v = value ?? ""; if (_unitName == v) return; _unitName = v; Notify(nameof(UnitName)); }
    }

    public decimal? Factor
    {
        get => _factor;
        set { _factor = (value is null || value <= 0) ? null : value; Notify(nameof(Factor)); }
    }

    public decimal? PriceSale        { get => _priceSale;        set { if (_priceSale == value) return;        _priceSale = value;        Notify(nameof(PriceSale)); } }
    public decimal? PricePurchase    { get => _pricePurchase;    set { if (_pricePurchase == value) return;    _pricePurchase = value;    Notify(nameof(PricePurchase)); } }
    public decimal? PriceWholesale   { get => _priceWholesale;   set { if (_priceWholesale == value) return;   _priceWholesale = value;   Notify(nameof(PriceWholesale)); } }
    public decimal? PriceRetail      { get => _priceRetail;      set { if (_priceRetail == value) return;      _priceRetail = value;      Notify(nameof(PriceRetail)); } }
    public decimal? PriceSpecial     { get => _priceSpecial;     set { if (_priceSpecial == value) return;     _priceSpecial = value;     Notify(nameof(PriceSpecial)); } }
    public decimal? PriceExport      { get => _priceExport;      set { if (_priceExport == value) return;      _priceExport = value;      Notify(nameof(PriceExport)); } }
    public decimal? PriceDistributor { get => _priceDistributor; set { if (_priceDistributor == value) return; _priceDistributor = value; Notify(nameof(PriceDistributor)); } }

    public string Barcode
    {
        get => _barcode;
        set { var v = value ?? ""; if (_barcode == v) return; _barcode = v; Notify(nameof(Barcode)); }
    }

    public bool HasContent =>
        !string.IsNullOrWhiteSpace(UnitName)
        || PriceSale.HasValue || PricePurchase.HasValue || PriceWholesale.HasValue
        || PriceRetail.HasValue || PriceSpecial.HasValue || PriceExport.HasValue
        || PriceDistributor.HasValue || !string.IsNullOrWhiteSpace(Barcode);

    private void Notify(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

// ====================================================================
//  MatComboOption — combo item with a stable key + localized display
// ====================================================================
public sealed class MatComboOption
{
    public MatComboOption(string key, string display)
    {
        Key = key ?? string.Empty;
        Display = display ?? string.Empty;
    }

    public string Key { get; }
    public string Display { get; }

    public override string ToString() => Display;
}

// ====================================================================
//  MatCard — Material Card window
// ====================================================================
public partial class MatCard : Window
{
    // ---------- State ----------
    private readonly ObservableCollection<MatUnitRow> _units = new();
    private readonly ObservableCollection<MatAttrRow> _attrs = new();
    private List<MatRepo.MatRec> _cache = new();

    private int _index = -1;
    private bool _isNew;
    private bool _isEditing;
    private long _currentId;
    private MatRepo.MatRec? _loaded;

    private static readonly Regex NumericInputRegex =
        new(@"^[0-9]*\.?[0-9]*$", RegexOptions.Compiled);

    // ================================================================
    //  Static constructor: numeric input filter for cells
    // ================================================================
    static MatCard()
    {
        EventManager.RegisterClassHandler(
            typeof(DataGridCell),
            TextCompositionManager.PreviewTextInputEvent,
            new TextCompositionEventHandler(OnAnyDataGridCellPreviewTextInput),
            handledEventsToo: true);
    }

    private static void OnAnyDataGridCellPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not DataGridCell cell) return;
        if (Window.GetWindow(cell) is not MatCard) return;

        var column = cell.Column;
        if (column == null || !IsNumericColumn(column)) return;

        var text = e.Text;
        if (string.IsNullOrEmpty(text)) return;

        if (!NumericInputRegex.IsMatch(text))
            e.Handled = true;
    }

    private static bool IsNumericColumn(DataGridColumn? column)
    {
        if (column == null) return false;

        var binding = (column as DataGridBoundColumn)?.Binding as System.Windows.Data.Binding;
        var path = binding?.Path?.Path ?? "";

        return path is nameof(MatUnitRow.Factor)
            or nameof(MatUnitRow.PriceSale)
            or nameof(MatUnitRow.PricePurchase)
            or nameof(MatUnitRow.PriceWholesale)
            or nameof(MatUnitRow.PriceRetail)
            or nameof(MatUnitRow.PriceSpecial)
            or nameof(MatUnitRow.PriceExport)
            or nameof(MatUnitRow.PriceDistributor);
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T t) return t;
            child = VisualTreeHelper.GetParent(child);
        }
        return null;
    }

    // ================================================================
    //  Constructor
    // ================================================================
    public MatCard()
    {
        InitializeComponent();
        ApplyDirection();

        try
        {
            AppServiceHost.Localization.LanguageChanged += OnLanguageChanged;
            Closed += (_, _) =>
            {
                try { AppServiceHost.Localization.LanguageChanged -= OnLanguageChanged; }
                catch { }
                RestoreOwnerWindow();
            };
        }
        catch { }

        try
        {
            DgUnits.CanUserAddRows = true;
            DgAttributes.CanUserAddRows = true;

            DgUnits.ItemsSource = _units;
            DgAttributes.ItemsSource = _attrs;

            DgUnits.AddHandler(
                Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler(DgUnits_OnPreviewKeyDown),
                handledEventsToo: true);

            DgAttributes.AddHandler(
                Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler(DgAttributes_OnPreviewKeyDown),
                handledEventsToo: true);

            InitCombos();
            EnsureUnitRows(5);
            ReloadCache();

            if (_cache.Count > 0)
            {
                _index = 0;
                LoadCurrent();
            }
            else
            {
                ClearForm();
                SetEditMode(false);
            }

            ShowSection(0);
            UpdateStatusBar();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Failed to load material data:\n" +
                ex.GetType().Name + ": " + ex.Message +
                (ex.InnerException != null ? "\n" + ex.InnerException.Message : ""),
                "Material Card",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            try
            {
                _cache = new();
                _index = -1;
                ClearForm();
                SetEditMode(false);
                ShowSection(0);
            }
            catch { }
        }
    }

    // ================================================================
    //  Excel-like Enter + Arrow navigation inside grids
    // ================================================================
    private void DgUnits_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not DataGrid dg) return;

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            dg.Dispatcher.BeginInvoke(
                new Action(() => MoveToNextCell(dg)),
                DispatcherPriority.Input);
            return;
        }

        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var focused = Keyboard.FocusedElement as DependencyObject;
            var focusedCell = FindVisualParent<DataGridCell>(focused);

            if (focusedCell == null || !focusedCell.IsEditing) return;

            e.Handled = true;

            var pressedKey = e.Key;
            dg.Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    dg.CommitEdit(DataGridEditingUnit.Cell, true);
                    dg.CommitEdit(DataGridEditingUnit.Row, true);
                    MoveInDirection(dg, pressedKey);
                }),
                DispatcherPriority.Input);
        }
    }

    private void DgAttributes_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not DataGrid dg) return;
        if (e.Key != Key.Enter) return;

        e.Handled = true;
        dg.Dispatcher.BeginInvoke(
            new Action(() => MoveToNextCell(dg)),
            DispatcherPriority.Input);
    }

    private static void MoveInDirection(DataGrid dg, Key direction)
    {
        var currentColumn = dg.CurrentCell.Column;
        if (currentColumn == null) return;

        var ordered = dg.Columns.Cast<DataGridColumn>()
            .OrderBy(c => c.DisplayIndex).ToList();

        int colIndex = ordered.IndexOf(currentColumn);
        if (colIndex < 0) return;

        int rowIndex = dg.Items.IndexOf(dg.CurrentCell.Item);
        if (rowIndex < 0) return;

        bool isRtl = dg.FlowDirection == FlowDirection.RightToLeft;

        int newCol = colIndex;
        int newRow = rowIndex;

        switch (direction)
        {
            case Key.Left:  newCol += isRtl ? 1 : -1; break;
            case Key.Right: newCol += isRtl ? -1 : 1; break;
            case Key.Up:    newRow--; break;
            case Key.Down:  newRow++; break;
            default: return;
        }

        if (newCol < 0 || newCol >= ordered.Count) return;
        if (newRow < 0 || newRow >= dg.Items.Count) return;

        var nextItem = dg.Items[newRow];
        var nextColumn = ordered[newCol];

        dg.CurrentCell = new DataGridCellInfo(nextItem, nextColumn);
        dg.ScrollIntoView(nextItem, nextColumn);
        dg.BeginEdit();
    }

    private static void MoveToNextCell(DataGrid dg)
    {
        var currentColumn = dg.CurrentCell.Column;
        if (currentColumn == null) return;

        dg.CommitEdit(DataGridEditingUnit.Cell, true);
        dg.CommitEdit(DataGridEditingUnit.Row, true);

        var ordered = dg.Columns.Cast<DataGridColumn>()
            .OrderBy(c => c.DisplayIndex).ToList();

        int colIndex = ordered.IndexOf(currentColumn);
        if (colIndex < 0) return;

        bool backward = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        int nextCol = backward ? colIndex - 1 : colIndex + 1;
        object nextItem = dg.CurrentCell.Item;

        if (nextCol >= ordered.Count)
        {
            int rowIndex = dg.Items.IndexOf(dg.CurrentCell.Item);
            if (rowIndex >= 0 && rowIndex < dg.Items.Count - 1)
            {
                nextItem = dg.Items[rowIndex + 1];
                nextCol = 0;
            }
            else return;
        }
        else if (nextCol < 0)
        {
            int rowIndex = dg.Items.IndexOf(dg.CurrentCell.Item);
            if (rowIndex > 0)
            {
                nextItem = dg.Items[rowIndex - 1];
                nextCol = ordered.Count - 1;
            }
            else return;
        }

        var nextColumn = ordered[nextCol];

        dg.CurrentCell = new DataGridCellInfo(nextItem, nextColumn);
        dg.ScrollIntoView(nextItem, nextColumn);
        dg.BeginEdit();
    }

    // ================================================================
    //  Restore owner window when this dialog closes
    // ================================================================
    private void RestoreOwnerWindow()
    {
        try
        {
            var owner = Owner;
            if (owner == null) return;

            if (owner.WindowState == WindowState.Minimized)
                owner.WindowState = WindowState.Normal;

            owner.Activate();
        }
        catch { }
    }

    // ================================================================
    //  Localization + direction
    // ================================================================
    private void ApplyDirection()
    {
        try { LangDirSv.ApplyToWindow(this); } catch { }

        FlowDirection = IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        try { UiLoczr.ApplyToWindow(this); } catch { }

        try
        {
            NumberSubstitution.SetCultureSource(this, NumberCultureSource.Override);
            NumberSubstitution.SetCultureOverride(this, CultureInfo.GetCultureInfo("en-US"));
            NumberSubstitution.SetSubstitution(this, System.Windows.Media.NumberSubstitutionMethod.European);
        }
        catch { }

        RefreshLocalizedTexts();
        UpdateNavigationArrows();
    }

    private static bool IsRtl => LangDirSv.IsRtl(App.CurrentLanguageCode);

    private static string L(string key, string fallback) => Loc.Get(key, fallback);

    private void RefreshLocalizedTexts()
    {
        Title = L("Inventory.MaterialCard", "Material Card");

        if (DgUnits != null && DgUnits.Columns.Count >= 11)
        {
            DgUnits.Columns[0].Header  = "#";
            DgUnits.Columns[1].Header  = L("MatCard.Unit",        "Unit");
            DgUnits.Columns[2].Header  = L("MatCard.Factor",      "Factor");
            DgUnits.Columns[3].Header  = L("MatCard.Sale",        "Sale");
            DgUnits.Columns[4].Header  = L("MatCard.Purchase",    "Purchase");
            DgUnits.Columns[5].Header  = L("MatCard.Wholesale",   "Wholesale");
            DgUnits.Columns[6].Header  = L("MatCard.Retail",      "Retail");
            DgUnits.Columns[7].Header  = L("MatCard.Special",     "Special");
            DgUnits.Columns[8].Header  = L("MatCard.Export",      "Export");
            DgUnits.Columns[9].Header  = L("MatCard.Distributor", "Distributor");
            DgUnits.Columns[10].Header = L("MatCard.Barcode",     "Barcode");
        }

        if (DgAttributes != null && DgAttributes.Columns.Count >= 3)
        {
            DgAttributes.Columns[0].Header = L("MatCard.AttrGroup", "Group");
            DgAttributes.Columns[1].Header = L("MatCard.AttrKey",   "Key");
            DgAttributes.Columns[2].Header = L("MatCard.AttrValue", "Value");
        }

        RefreshComboDisplays();
    }

    private void UpdateNavigationArrows()
    {
        var rtl = IsRtl;
        BtnNavFirst.Content = rtl ? "▶|" : "|◀";
        BtnNavPrev.Content  = rtl ? "▶"  : "◀";
        BtnNavNext.Content  = rtl ? "◀"  : "▶";
        BtnNavLast.Content  = rtl ? "|◀" : "▶|";

        BtnNavFirst.FlowDirection = FlowDirection.LeftToRight;
        BtnNavPrev.FlowDirection  = FlowDirection.LeftToRight;
        BtnNavNext.FlowDirection  = FlowDirection.LeftToRight;
        BtnNavLast.FlowDirection  = FlowDirection.LeftToRight;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        try { Dispatcher.Invoke(ApplyDirection); }
        catch { ApplyDirection(); }
    }

    // ================================================================
    //  Combos
    // ================================================================
    private void InitCombos()
    {
        CmbItemType.ItemsSource = new[]
        {
            new MatComboOption("Stock",    L("MatCard.ItemType.Stock",    "Stock")),
            new MatComboOption("Service",  L("MatCard.ItemType.Service",  "Service")),
            new MatComboOption("NonStock", L("MatCard.ItemType.NonStock", "Non-stock")),
            new MatComboOption("Kit",      L("MatCard.ItemType.Kit",      "Kit"))
        };

        CmbStatus.ItemsSource = new[]
        {
            new MatComboOption("Active",   L("MatCard.Status.Active",   "Active")),
            new MatComboOption("Inactive", L("MatCard.Status.Inactive", "Inactive"))
        };

        CmbCostMethod.ItemsSource = new[]
        {
            new MatComboOption("WeightedAvg",  L("MatCard.CostMethod.WeightedAvg",  "Weighted Average")),
            new MatComboOption("FIFO",         L("MatCard.CostMethod.FIFO",         "FIFO")),
            new MatComboOption("LIFO",         L("MatCard.CostMethod.LIFO",         "LIFO")),
            new MatComboOption("Standard",     L("MatCard.CostMethod.Standard",     "Standard")),
            new MatComboOption("LastPurchase", L("MatCard.CostMethod.LastPurchase", "Last Purchase"))
        };

        CmbAbcClass.ItemsSource = new[]
        {
            new MatComboOption("A", "A"),
            new MatComboOption("B", "B"),
            new MatComboOption("C", "C")
        };

        CmbPriceCurrency.ItemsSource = new[]
        {
            new MatComboOption("SYP", "SYP"),
            new MatComboOption("USD", "USD"),
            new MatComboOption("EUR", "EUR"),
            new MatComboOption("TRY", "TRY"),
            new MatComboOption("SAR", "SAR"),
            new MatComboOption("AED", "AED")
        };

       
        // نُبقي هذا الكومبو للعرض فقط، بخيار واحد.
        CmbColor.ItemsSource = new[]
        {
            new MatComboOption("Gray", L("MatCard.Color.Gray", "Gray"))
        };
        CmbColor.SelectedIndex = 0;

        InitGroups();
        RefreshComboDisplays();
    }

    private void InitGroups()
    {
        var groups = new List<MatComboOption>();

        try
        {
            var gt =
                Type.GetType("ShouTech.App.Services.MatGroupRepo")
                ?? AppDomain.CurrentDomain
                    .GetAssemblies()
                    .Select(a => a.GetType("ShouTech.App.Services.MatGroupRepo"))
                    .FirstOrDefault(x => x != null);

            if (gt != null)
            {
                var load = gt.GetMethod(
                    "LoadAll",
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static);

                var list = load?.Invoke(null, null) as System.Collections.IEnumerable;

                if (list != null)
                {
                    foreach (var item in list)
                    {
                        var code = item.GetType().GetProperty("Code")?.GetValue(item)?.ToString();
                        if (string.IsNullOrWhiteSpace(code)) continue;

                        var primaryName = item.GetType().GetProperty("Name")?.GetValue(item)?.ToString();
                        var nameEn      = item.GetType().GetProperty("NameEn")?.GetValue(item)?.ToString();

                        var lang = App.CurrentLanguageCode?.Trim().ToLowerInvariant();

                        var name = lang switch
                        {
                            "ar" => string.IsNullOrWhiteSpace(primaryName) ? nameEn : primaryName,
                            _    => string.IsNullOrWhiteSpace(nameEn) ? primaryName : nameEn
                        };

                        var display = string.IsNullOrWhiteSpace(name) ? code : code + " - " + name;
                        groups.Add(new MatComboOption(code, display));
                    }
                }
            }
        }
        catch { }

        if (groups.Count == 0)
        {
            try
            {
                groups = MatRepo.LoadAll()
                    .Select(x => x.GroupCode)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => new MatComboOption(x!, x!))
                    .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(x => x.First())
                    .OrderBy(x => x.Key)
                    .ToList();
            }
            catch { groups = new(); }
        }

        CmbGroup.ItemsSource = groups;
    }

    private void RefreshComboDisplays()
    {
        RefreshStaticCombo(CmbItemType, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Stock"]    = L("MatCard.ItemType.Stock",    "Stock"),
            ["Service"]  = L("MatCard.ItemType.Service",  "Service"),
            ["NonStock"] = L("MatCard.ItemType.NonStock", "Non-stock"),
            ["Kit"]      = L("MatCard.ItemType.Kit",      "Kit")
        });

        RefreshStaticCombo(CmbStatus, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Active"]   = L("MatCard.Status.Active",   "Active"),
            ["Inactive"] = L("MatCard.Status.Inactive", "Inactive")
        });

        RefreshStaticCombo(CmbCostMethod, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["WeightedAvg"]  = L("MatCard.CostMethod.WeightedAvg",  "Weighted Average"),
            ["FIFO"]         = L("MatCard.CostMethod.FIFO",         "FIFO"),
            ["LIFO"]         = L("MatCard.CostMethod.LIFO",         "LIFO"),
            ["Standard"]     = L("MatCard.CostMethod.Standard",     "Standard"),
            ["LastPurchase"] = L("MatCard.CostMethod.LastPurchase", "Last Purchase")
        });

        // القائمة مختصرة الآن بخيار واحد فقط (Gray) — اللون موحّد مركزياً.
        RefreshStaticCombo(CmbColor, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Gray"] = L("MatCard.Color.Gray", "Gray")
        });
    }

    private static void RefreshStaticCombo(ComboBox combo, IReadOnlyDictionary<string, string> labels)
    {
        var selected = GetComboKey(combo);
        var options = labels.Select(x => new MatComboOption(x.Key, x.Value)).ToList();

        combo.ItemsSource = options;

        if (!string.IsNullOrWhiteSpace(selected)) SetCombo(combo, selected);
    }

    // ================================================================
    //  Grid row management
    // ================================================================
    private void EnsureUnitRows(int count)
    {
        while (_units.Count < count)
        {
            _units.Add(new MatUnitRow
            {
                LineNo = _units.Count + 1,
                UnitName = "",
                Factor = null,
                Barcode = ""
            });
        }
        RenumberUnits();
    }

    private void RenumberUnits()
    {
        for (var i = 0; i < _units.Count; i++) _units[i].LineNo = i + 1;
    }

    // ================================================================
    //  Sections
    // ================================================================
    private void ShowSection(int index)
    {
        PanelDesc.Visibility     = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelUnits.Visibility    = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelStock.Visibility    = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelAccounts.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        PanelExtra.Visibility    = index == 4 ? Visibility.Visible : Visibility.Collapsed;

        var on  = (Style)FindResource("SecBtnOn");
        var off = (Style)FindResource("SecBtn");

        NavDesc.Style     = index == 0 ? on : off;
        NavUnits.Style    = index == 1 ? on : off;
        NavStock.Style    = index == 2 ? on : off;
        NavAccounts.Style = index == 3 ? on : off;
        NavExtra.Style    = index == 4 ? on : off;
    }

    private void NavSection_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out var index))
            ShowSection(index);
    }

    // ================================================================
    //  Cache + navigation
    // ================================================================
    private void ReloadCache()
    {
        try { _cache = MatRepo.LoadAll(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
            _cache = new();
        }
        UpdateNav();
    }

    private void UpdateNav()
    {
        TxtNavPos.Text = _cache.Count == 0 ? "0 / 0" : $"{_index + 1} / {_cache.Count}";
    }

    private void LoadCurrent()
    {
        if (_index < 0 || _index >= _cache.Count) { ClearForm(); return; }

        try
        {
            MatRepo.MatRec? full = null;
            try { full = MatRepo.LoadById(_cache[_index].Id, true); }
            catch { }

            var m = full ?? _cache[_index];

            _loaded = m;
            _currentId = m.Id;
            _isNew = false;

            BindToUi(m);
            SetEditMode(false);
            UpdateNav();
            UpdateStatusBar();

            TxtMeta.Text = "ID: " + m.Id;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Unable to load material:\n" + ex.Message,
                Title, MessageBoxButton.OK, MessageBoxImage.Error);

            ClearForm();
            SetEditMode(false);
        }
    }

    // ================================================================
    //  Clear / Bind / Collect
    // ================================================================
    private void ClearForm()
    {
        _currentId = 0;
        _loaded = null;

        TxtCode.Clear();
        TxtName.Clear();
        TxtNameEn.Clear();
        TxtCategory.Clear();
        TxtBrand.Clear();
        TxtModel.Clear();
        TxtSizeSpec.Clear();
        TxtManufacturer.Clear();
        TxtOriginCountry.Clear();
        TxtSource.Clear();
        TxtAltCode.Clear();
        TxtGtin.Clear();
        TxtSupplierCode.Clear();
        TxtNotes.Clear();

        TxtMinQty.Text = "0";
        TxtMaxQty.Text = "0";
        TxtCost.Text = "0";
        TxtTaxRate.Text = "0";
        TxtQtyOnHand.Text = "0";
        TxtReorderQty.Text = "0";
        TxtSafetyStock.Text = "0";
        TxtShelfBin.Clear();
        TxtLeadTimeDays.Text = "0";
        TxtWeightNet.Text = "0";
        TxtWeightGross.Text = "0";
        TxtShelfLifeDays.Text = "0";
        TxtImagePath.Clear();

        TxtAccInventory.Clear();
        TxtAccSales.Clear();
        TxtAccSalesReturn.Clear();
        TxtAccCogs.Clear();
        TxtAccPurchase.Clear();
        TxtAccPurchaseReturn.Clear();
        TxtAccExpense.Clear();
        TxtAccWip.Clear();

        ChkInactive.IsChecked = false;
        ChkIsStocked.IsChecked = true;
        ChkIsPurchased.IsChecked = true;
        ChkIsSold.IsChecked = true;
        ChkIsProduced.IsChecked = false;
        ChkIsService.IsChecked = false;
        ChkHasSerial.IsChecked = false;
        ChkHasExpiry.IsChecked = false;
        ChkHasBatch.IsChecked = false;
        ChkIsTaxable.IsChecked = false;
        ChkPriceIncludesTax.IsChecked = false;
        ChkAllowNegative.IsChecked = false;
        ChkTrackLocation.IsChecked = false;
        ChkQualityCheck.IsChecked = false;
        ChkAllowSale.IsChecked = true;
        ChkAllowPurchase.IsChecked = true;
        ChkAllowReturn.IsChecked = true;
        ChkSalesBlocked.IsChecked = false;

        SetCombo(CmbStatus, "Active");
        SetCombo(CmbItemType, "Stock");
        SetCombo(CmbColor, "Gray");

        CmbGroup.SelectedIndex = -1;
        CmbAbcClass.SelectedIndex = -1;
        CmbPriceCurrency.SelectedIndex = -1;
        CmbCostMethod.SelectedIndex = -1;
        CmbDefaultWarehouse.SelectedIndex = -1;

        _units.Clear();
        EnsureUnitRows(5);
        _attrs.Clear();

        ImgPreview.Source = null;
        TxtMeta.Text = "";
    }

    private static decimal D(string? value)
    {
        if (decimal.TryParse(value?.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var result))
            return result;

        if (decimal.TryParse(value?.Trim(), NumberStyles.Any, CultureInfo.CurrentCulture, out result))
            return result;

        return 0;
    }

    private static int I(string? value)
    {
        return int.TryParse(value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)
            ? result
            : 0;
    }

    private static string S(string? value) => value?.Trim() ?? "";

    private static string? SN(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void BindToUi(MatRepo.MatRec m)
    {
        TxtCode.Text = m.Code;
        TxtName.Text = m.Name;
        TxtNameEn.Text = m.NameEn;

        SetCombo(CmbGroup, m.GroupCode);
        SetCombo(CmbStatus, m.Status);
        SetCombo(CmbItemType, m.ItemType);

        ChkInactive.IsChecked =
            string.Equals(m.Status, "Inactive", StringComparison.OrdinalIgnoreCase);

        TxtCategory.Text = m.Category ?? "";
        TxtBrand.Text = m.Brand ?? "";
        TxtModel.Text = m.Model ?? "";

        SetCombo(CmbColor, "Gray");

        TxtSizeSpec.Text = m.SizeSpec ?? "";
        TxtManufacturer.Text = m.Manufacturer ?? "";
        TxtOriginCountry.Text = m.OriginCountry ?? "";
        TxtSource.Text = m.Source ?? "";
        TxtAltCode.Text = m.AltCode ?? "";
        TxtGtin.Text = m.Gtin ?? "";
        TxtSupplierCode.Text = m.SupplierCode ?? "";
        SetCombo(CmbAbcClass, m.AbcClass);
        TxtNotes.Text = m.Notes ?? "";

        ChkIsStocked.IsChecked = m.IsStocked;
        ChkIsPurchased.IsChecked = m.IsPurchased;
        ChkIsSold.IsChecked = m.IsSold;
        ChkIsProduced.IsChecked = m.IsProduced;
        ChkIsService.IsChecked = m.IsService;

        TxtMinQty.Text = m.MinQty.ToString(CultureInfo.InvariantCulture);
        TxtMaxQty.Text = m.MaxQty.ToString(CultureInfo.InvariantCulture);
        SetCombo(CmbPriceCurrency, m.PriceCurrency);
        TxtCost.Text = m.Cost.ToString(CultureInfo.InvariantCulture);
        SetCombo(CmbCostMethod, m.CostMethod);
        TxtTaxRate.Text = m.TaxRate.ToString(CultureInfo.InvariantCulture);
        ChkIsTaxable.IsChecked = m.IsTaxable;
        ChkPriceIncludesTax.IsChecked = m.PriceIncludesTax;
        ChkHasSerial.IsChecked = m.HasSerial;
        ChkHasExpiry.IsChecked = m.HasExpiry;
        ChkHasBatch.IsChecked = m.HasBatch;
        TxtShelfLifeDays.Text = m.ShelfLifeDays.ToString(CultureInfo.InvariantCulture);

        _units.Clear();

        decimal? N(decimal v) => v == 0 ? (decimal?)null : v;

        void AddUnit(string? name, decimal factor, string? barcode, bool first)
        {
            if (string.IsNullOrWhiteSpace(name) && !first) return;

            _units.Add(new MatUnitRow
            {
                LineNo = _units.Count + 1,
                UnitName = name ?? "",
                Factor = factor <= 0 ? (decimal?)null : factor,
                Barcode = barcode ?? "",
                PriceSale        = first ? N(m.PriceList)        : null,
                PricePurchase    = first ? N(m.Cost)             : null,
                PriceRetail      = first ? N(m.PriceRetail)      : null,
                PriceWholesale   = first ? N(m.PriceWholesale)   : null,
                PriceSpecial     = first ? N(m.PriceSpecial)     : null,
                PriceExport      = first ? N(m.PriceExport)      : null,
                PriceDistributor = first ? N(m.PriceDistributor) : null
            });
        }

        AddUnit(m.Unit1, m.Unit1Factor, m.Unit1Barcode, true);
        AddUnit(m.Unit2, m.Unit2Factor, m.Unit2Barcode, false);
        AddUnit(m.Unit3, m.Unit3Factor, m.Unit3Barcode, false);
        AddUnit(m.Unit4, m.Unit4Factor, m.Unit4Barcode, false);
        AddUnit(m.Unit5, m.Unit5Factor, m.Unit5Barcode, false);
        EnsureUnitRows(5);

        TxtQtyOnHand.Text = m.QtyOnHand.ToString(CultureInfo.InvariantCulture);
        TxtReorderQty.Text = m.ReorderQty.ToString(CultureInfo.InvariantCulture);
        TxtSafetyStock.Text = m.SafetyStock.ToString(CultureInfo.InvariantCulture);
        SetCombo(CmbDefaultWarehouse, m.DefaultWarehouse);
        TxtShelfBin.Text = m.ShelfBin ?? "";
        TxtLeadTimeDays.Text = m.LeadTimeDays.ToString(CultureInfo.InvariantCulture);
        TxtWeightNet.Text = m.WeightNet.ToString(CultureInfo.InvariantCulture);
        TxtWeightGross.Text = m.WeightGross.ToString(CultureInfo.InvariantCulture);
        ChkAllowNegative.IsChecked = m.AllowNegative;
        ChkTrackLocation.IsChecked = m.TrackLocation;
        ChkQualityCheck.IsChecked = m.QualityCheckRequired;

        TxtAccInventory.Text = m.AccInventory ?? "";
        TxtAccSales.Text = m.AccSales ?? "";
        TxtAccSalesReturn.Text = m.AccSalesReturn ?? "";
        TxtAccCogs.Text = m.AccCogs ?? "";
        TxtAccPurchase.Text = m.AccPurchase ?? "";
        TxtAccPurchaseReturn.Text = m.AccPurchaseReturn ?? "";
        TxtAccExpense.Text = m.AccExpense ?? "";
        TxtAccWip.Text = m.AccWip ?? "";
        ChkAllowSale.IsChecked = m.AllowSale;
        ChkAllowPurchase.IsChecked = m.AllowPurchase;
        ChkAllowReturn.IsChecked = m.AllowReturn;
        ChkSalesBlocked.IsChecked = m.SalesBlocked;

        TxtImagePath.Text = m.ImagePath ?? "";
        LoadImage(m.ImagePath);

        _attrs.Clear();

        if (m.Attributes != null)
        {
            foreach (var attribute in m.Attributes)
                _attrs.Add(attribute);
        }
    }

    private MatRepo.MatRec Collect()
    {
        var m = _loaded != null ? CloneSparse(_loaded) : new MatRepo.MatRec();

        m.Id = _currentId;

        m.Code = S(TxtCode.Text);
        m.NameAr = S(TxtName.Text);
        m.NameEn = S(TxtNameEn.Text);
        m.GroupCode = GetComboKey(CmbGroup);

        m.Status = ChkInactive.IsChecked == true
            ? "Inactive"
            : GetComboKey(CmbStatus) ?? "Active";

        m.ItemType = GetComboKey(CmbItemType) ?? "Stock";

        m.Category = SN(TxtCategory.Text);
        m.Brand = SN(TxtBrand.Text);
        m.Model = SN(TxtModel.Text);

        // اللون موحّد مركزياً — نخزّن "Gray" دائماً
        m.Color = "Gray";

        m.SizeSpec = SN(TxtSizeSpec.Text);
        m.Manufacturer = SN(TxtManufacturer.Text);
        m.OriginCountry = SN(TxtOriginCountry.Text);
        m.Source = SN(TxtSource.Text);
        m.AltCode = SN(TxtAltCode.Text);
        m.Gtin = SN(TxtGtin.Text);
        m.SupplierCode = SN(TxtSupplierCode.Text);
        m.AbcClass = SN(GetComboKey(CmbAbcClass));
        m.Notes = S(TxtNotes.Text);

        m.IsStocked = ChkIsStocked.IsChecked == true;
        m.IsPurchased = ChkIsPurchased.IsChecked == true;
        m.IsSold = ChkIsSold.IsChecked == true;
        m.IsProduced = ChkIsProduced.IsChecked == true;
        m.IsService = ChkIsService.IsChecked == true;

        m.MinQty = D(TxtMinQty.Text);
        m.MaxQty = D(TxtMaxQty.Text);
        m.PriceCurrency = S(GetComboKey(CmbPriceCurrency));
        m.Cost = D(TxtCost.Text);
        m.CostMethod = GetComboKey(CmbCostMethod) ?? "WeightedAvg";
        m.TaxRate = D(TxtTaxRate.Text);
        m.IsTaxable = ChkIsTaxable.IsChecked == true;
        m.PriceIncludesTax = ChkPriceIncludesTax.IsChecked == true;
        m.HasSerial = ChkHasSerial.IsChecked == true;
        m.HasExpiry = ChkHasExpiry.IsChecked == true;
        m.HasBatch = ChkHasBatch.IsChecked == true;
        m.ShelfLifeDays = I(TxtShelfLifeDays.Text);

        var active = _units.Where(u => u.HasContent).ToList();
        if (active.Count == 0 && _units.Count > 0) active.Add(_units[0]);

        MatUnitRow? U(int index) => index < active.Count ? active[index] : null;

        var u1 = U(0); var u2 = U(1); var u3 = U(2); var u4 = U(3); var u5 = U(4);

        decimal Z(decimal? v) => v ?? 0m;

        m.Unit1 = u1?.UnitName; m.Unit1Factor = Z(u1?.Factor); m.Unit1Barcode = SN(u1?.Barcode);
        m.Unit2 = u2?.UnitName; m.Unit2Factor = Z(u2?.Factor); m.Unit2Barcode = SN(u2?.Barcode);
        m.Unit3 = u3?.UnitName; m.Unit3Factor = Z(u3?.Factor); m.Unit3Barcode = SN(u3?.Barcode);
        m.Unit4 = u4?.UnitName; m.Unit4Factor = Z(u4?.Factor); m.Unit4Barcode = SN(u4?.Barcode);
        m.Unit5 = u5?.UnitName; m.Unit5Factor = Z(u5?.Factor); m.Unit5Barcode = SN(u5?.Barcode);

        m.DefaultUnit = m.Unit1;

        m.PriceList        = Z(u1?.PriceSale);
        m.PriceRetail      = Z(u1?.PriceRetail);
        m.PriceWholesale   = Z(u1?.PriceWholesale);
        m.PriceSpecial     = Z(u1?.PriceSpecial);
        m.PriceExport      = Z(u1?.PriceExport);
        m.PriceDistributor = Z(u1?.PriceDistributor);
        m.PriceMin = 0;

        if (u1?.PricePurchase is not null) m.Cost = u1.PricePurchase.Value;

        m.ReorderQty = D(TxtReorderQty.Text);
        m.SafetyStock = D(TxtSafetyStock.Text);
        m.DefaultWarehouse = SN(GetComboKey(CmbDefaultWarehouse));
        m.ShelfBin = SN(TxtShelfBin.Text);
        m.LeadTimeDays = I(TxtLeadTimeDays.Text);
        m.WeightNet = D(TxtWeightNet.Text);
        m.WeightGross = D(TxtWeightGross.Text);
        m.AllowNegative = ChkAllowNegative.IsChecked == true;
        m.TrackLocation = ChkTrackLocation.IsChecked == true;
        m.QualityCheckRequired = ChkQualityCheck.IsChecked == true;

        m.AccInventory = SN(TxtAccInventory.Text);
        m.AccSales = SN(TxtAccSales.Text);
        m.AccSalesReturn = SN(TxtAccSalesReturn.Text);
        m.AccCogs = SN(TxtAccCogs.Text);
        m.AccPurchase = SN(TxtAccPurchase.Text);
        m.AccPurchaseReturn = SN(TxtAccPurchaseReturn.Text);
        m.AccExpense = SN(TxtAccExpense.Text);
        m.AccWip = SN(TxtAccWip.Text);
        m.AllowSale = ChkAllowSale.IsChecked == true;
        m.AllowPurchase = ChkAllowPurchase.IsChecked == true;
        m.AllowReturn = ChkAllowReturn.IsChecked == true;
        m.SalesBlocked = ChkSalesBlocked.IsChecked == true;

        m.ImagePath = SN(TxtImagePath.Text);

        m.Attributes = _attrs.Where(a => !string.IsNullOrWhiteSpace(a.Key)).ToList();

        return m;
    }

    private static MatRepo.MatRec CloneSparse(MatRepo.MatRec src)
    {
        return new MatRepo.MatRec
        {
            Id = src.Id,
            NamePrintAr = src.NamePrintAr, NamePrintEn = src.NamePrintEn,
            ShortName = src.ShortName, SearchName = src.SearchName,
            OldCode = src.OldCode, CustomerCode = src.CustomerCode,
            ManufacturerCode = src.ManufacturerCode, HsCode = src.HsCode,
            SkuExternal = src.SkuExternal, PosName = src.PosName,
            SubCategory = src.SubCategory, Grade = src.Grade,
            Class1 = src.Class1, Class2 = src.Class2, Class3 = src.Class3,
            Class4 = src.Class4, Class5 = src.Class5,
            ProductLine = src.ProductLine,
            Season = src.Season, LifecycleStatus = src.LifecycleStatus,
            MakeOrBuy = src.MakeOrBuy, StockStage = src.StockStage,
            WeightUnit = src.WeightUnit, Volume = src.Volume, VolumeUnit = src.VolumeUnit,
            Length = src.Length, Width = src.Width, Height = src.Height, DimUnit = src.DimUnit,
            Area = src.Area, AreaUnit = src.AreaUnit,
            PackQty = src.PackQty, UnitsPerParcel = src.UnitsPerParcel,
            BrandOwner = src.BrandOwner, WarrantyMonths = src.WarrantyMonths,
            CatalogueRef = src.CatalogueRef, WebUrl = src.WebUrl, Tags = src.Tags,
            PurchaseUnit = src.PurchaseUnit, SalesUnit = src.SalesUnit,
            StandardCost = src.StandardCost, LastPurchaseCost = src.LastPurchaseCost,
            AvgCost = src.AvgCost, CostCurrency = src.CostCurrency,
            OverheadPct = src.OverheadPct, LandedCost = src.LandedCost,
            LastPurchaseDate = src.LastPurchaseDate,
            PriceOnline = src.PriceOnline, MarginTargetPct = src.MarginTargetPct,
            DiscountMaxPct = src.DiscountMaxPct, AllowInvoiceDisc = src.AllowInvoiceDisc,
            LotSize = src.LotSize, OrderMultiple = src.OrderMultiple,
            EconomicOrderQty = src.EconomicOrderQty,
            ReplenishmentMethod = src.ReplenishmentMethod,
            AlertBeforeExpiryDays = src.AlertBeforeExpiryDays, HasLot = src.HasLot,
            TaxCode = src.TaxCode, TaxAccount = src.TaxAccount, TaxType = src.TaxType,
            IsZeroRated = src.IsZeroRated, CommissionPct = src.CommissionPct,
            BonusQty = src.BonusQty, BonusItemCode = src.BonusItemCode,
            MinSaleQty = src.MinSaleQty, MaxSaleQty = src.MaxSaleQty,
            ImagePath2 = src.ImagePath2, AttachmentPath = src.AttachmentPath,
            Description = src.Description,
            InternalNotes = src.InternalNotes, SpecSheet = src.SpecSheet,
            LabelText = src.LabelText, UnitsJson = src.UnitsJson,
            PricesJson = src.PricesJson, AttributesJson = src.AttributesJson,
            ExtraBarcodes = src.ExtraBarcodes?.ToList() ?? new(),
            PriceLines = src.PriceLines?.ToList() ?? new(),
            Suppliers = src.Suppliers?.ToList() ?? new()
        };
    }

    private static string? GetComboKey(ComboBox? combo)
    {
        if (combo == null) return null;
        if (combo.SelectedItem is MatComboOption option) return option.Key;
        if (combo.SelectedItem != null)
        {
            var selected = combo.SelectedItem.ToString();
            return string.IsNullOrWhiteSpace(selected) ? null : ExtractCode(selected);
        }
        return string.IsNullOrWhiteSpace(combo.Text) ? null : ExtractCode(combo.Text);
    }

    private static void SetCombo(ComboBox? combo, string? value)
    {
        if (combo == null) return;

        if (string.IsNullOrWhiteSpace(value)) { combo.SelectedIndex = -1; combo.Text = ""; return; }

        var key = value.Trim();
        var match = combo.Items.Cast<object>().FirstOrDefault(item =>
        {
            if (item is MatComboOption option)
                return string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase);
            return string.Equals(item?.ToString(), key, StringComparison.OrdinalIgnoreCase);
        });

        if (match != null) { combo.SelectedItem = match; return; }
        combo.SelectedIndex = -1;
        combo.Text = key;
    }

    private static string? ExtractCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        var index = value.IndexOf(" -", StringComparison.Ordinal);
        return index > 0 ? value[..index].Trim() : value;
    }

    // ================================================================
    //  Edit mode
    // ================================================================
    private void SetEditMode(bool editing)
    {
        _isEditing = editing;
        var readOnly = !editing;

        foreach (var tb in FindVisualChildren<TextBox>(this))
        {
            if (tb.Name == "TxtQtyOnHand") { tb.IsReadOnly = true; continue; }
            if (tb.Name == "TxtCode" && !_isNew) { tb.IsReadOnly = true; continue; }
            if (tb.Name == "TxtGoto") { tb.IsReadOnly = false; continue; }
            tb.IsReadOnly = readOnly;
        }

        foreach (var cb in FindVisualChildren<ComboBox>(this))
        {
            // CmbColor معطّل دائماً (اللون موحّد) لكن نبقيه مرئياً
            if (cb.Name == "CmbColor") { cb.IsEnabled = false; continue; }
            cb.IsEnabled = editing;
        }

        foreach (var ck in FindVisualChildren<CheckBox>(this)) ck.IsEnabled = editing;

        DgUnits.IsReadOnly = readOnly;
        DgAttributes.IsReadOnly = readOnly;

        BtnSave.IsEnabled = editing;
        BtnCancel.IsEnabled = editing;
        BtnEdit.IsEnabled = !editing && _currentId != 0;
        BtnDelete.IsEnabled = !editing && _currentId != 0;
        BtnNew.IsEnabled = !editing;
    }

    // ================================================================
    //  Commands
    // ================================================================
    private void New_Click(object sender, RoutedEventArgs e)
    {
        _isNew = true;
        _currentId = 0;
        _loaded = null;

        ClearForm();

        try { TxtCode.Text = MatRepo.NextCode(); }
        catch { TxtCode.Text = "0001"; }

        TxtCode.IsReadOnly = false;

        SetEditMode(true);
        ShowSection(0);
        TxtName.Focus();
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (_currentId == 0) return;
        SetEditMode(true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_isNew) { ClearForm(); SetEditMode(false); }
        else LoadCurrent();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!_isEditing) return;

        if (string.IsNullOrWhiteSpace(TxtCode.Text) ||
            string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show(this,
                L("MatCard.ErrRequired", "Code and name are required."),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            DgUnits.CommitEdit(DataGridEditingUnit.Cell, true);
            DgUnits.CommitEdit(DataGridEditingUnit.Row, true);

            var record = Collect();
            var saved = MatRepo.Save(record, _isNew);

            _isNew = false;
            _currentId = saved.Id;

            ReloadCache();
            _index = Math.Max(0, _cache.FindIndex(x => x.Id == saved.Id));
            LoadCurrent();

            MessageBox.Show(this,
                L("MatCard.Saved", "Saved successfully."),
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_currentId == 0) return;

        if (MessageBox.Show(this,
                L("MatCard.ConfirmDelete", "Delete or disable this material?"),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            MatRepo.SoftDelete(_currentId);
            ReloadCache();

            if (_cache.Count == 0) { ClearForm(); SetEditMode(false); }
            else { _index = Math.Min(_index, _cache.Count - 1); LoadCurrent(); }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void NavFirst_Click(object sender, RoutedEventArgs e)
    {
        if (_cache.Count == 0) return;
        _index = 0;
        LoadCurrent();
    }

    private void NavPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_index > 0) { _index--; LoadCurrent(); }
    }

    private void NavNext_Click(object sender, RoutedEventArgs e)
    {
        if (_index < _cache.Count - 1) { _index++; LoadCurrent(); }
    }

    private void NavLast_Click(object sender, RoutedEventArgs e)
    {
        if (_cache.Count == 0) return;
        _index = _cache.Count - 1;
        LoadCurrent();
    }

    // ================================================================
    //  Quick navigation (search)
    // ================================================================
    private void Goto_Click(object sender, RoutedEventArgs e)
    {
        NavigateToSearchQuery();
    }

    private void TxtGoto_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            NavigateToSearchQuery();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            TxtGoto.Clear();
        }
    }

    private void NavigateToSearchQuery()
    {
        var query = TxtGoto.Text?.Trim() ?? "";

        if (_cache.Count == 0)
        {
            MessageBox.Show(this,
                L("MatCard.NoMaterials", "No materials loaded."),
                Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var items = _cache.Select(m =>
        {
            string code     = m.Code         ?? "";
            string name     = m.Name         ?? "";
            string nameEn   = m.NameEn       ?? "";
            string group    = m.GroupCode    ?? "";
            string gtin     = m.Gtin         ?? "";
            string altCode  = m.AltCode      ?? "";
            string supplier = m.SupplierCode ?? "";

            return new SerWinItem
            {
                Payload    = m,
                Id         = m.Id,
                SearchText = string.Join(" ", code, name, nameEn, group, gtin, altCode, supplier),
                Values = new Dictionary<string, object?>
                {
                    ["Code"]   = m.Code,
                    ["Name"]   = m.Name,
                    ["NameEn"] = m.NameEn,
                    ["Group"]  = m.GroupCode,
                    ["Status"] = m.Status
                }
            };
        }).ToList();

        var cols = new List<SerWinColumn>
        {
            new() { Key = "Code",   Header = L("MatCard.Code",        "Code"),   Width = 90 },
            new() { Key = "Name",   Header = L("MatCard.Name",        "Name"),   Fill = true },
            new() { Key = "NameEn", Header = L("MatCard.LatinName",   "Latin"),  Width = 180 },
            new() { Key = "Group",  Header = L("MatCard.Group",       "Group"),  Width = 90 },
            new() { Key = "Status", Header = L("MatCard.StatusLabel", "Status"), Width = 80 }
        };

        var picked = SerWin.Pick(
            owner: this,
            title: L("Inventory.SearchMaterial", "Search Material"),
            items: items,
            columns: cols,
            initialQuery: query);

        if (picked?.Payload is not MatRepo.MatRec mat) return;

        var idx = _cache.FindIndex(x => x.Id == mat.Id);

        if (idx < 0)
        {
            ReloadCache();
            idx = _cache.FindIndex(x => x.Id == mat.Id);
        }

        if (idx >= 0)
        {
            _index = idx;
            LoadCurrent();
            TxtCode.Focus();
        }
    }

    // ================================================================
    //  Color VisuId
    // ================================================================
    private void Color_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // اللون يُدار مركزياً من ملف الثيم.
        // لا يوجد منطق محلي لتغيير الألوان.
    }

    // ================================================================
    //  Status bar (company + user)
    // ================================================================
    private void UpdateStatusBar()
    {
        try
        {
            var company = GetCurrentCompanyName();
            var user = GetCurrentUsername();

            if (TxtStatusCompany != null)
                TxtStatusCompany.Text = string.IsNullOrWhiteSpace(company) ? "—" : company;

            if (TxtStatusUser != null)
                TxtStatusUser.Text = string.IsNullOrWhiteSpace(user) ? "—" : user;
        }
        catch { }
    }

    private static string GetCurrentCompanyName()
    {
        try
        {
            var t = typeof(AppState);
            foreach (var name in new[] { "CurrentCompanyName", "CompanyName" })
            {
                var p = t.GetProperty(name,
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static);
                if (p != null)
                {
                    var v = p.GetValue(null)?.ToString();
                    if (!string.IsNullOrWhiteSpace(v)) return v!;
                }
            }
        }
        catch { }
        return AppState.CurrentCompanyCode ?? "";
    }

    private static string GetCurrentUsername()
    {
        try
        {
            var t = typeof(AppState);
            foreach (var name in new[]
            {
                "CurrentUsername", "CurrentUser", "Username",
                "UserName", "LoggedUser", "CurrentUserName"
            })
            {
                var p = t.GetProperty(name,
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static);
                if (p != null)
                {
                    var v = p.GetValue(null)?.ToString();
                    if (!string.IsNullOrWhiteSpace(v)) return v!;
                }
            }
        }
        catch { }
        return "";
    }

    // ================================================================
    //  Image
    // ================================================================
    private void BrowseImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            TxtImagePath.Text = dialog.FileName;
            LoadImage(dialog.FileName);
        }
    }

    private void LoadImage(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                ImgPreview.Source = null;
                return;
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();

            ImgPreview.Source = bitmap;
        }
        catch
        {
            ImgPreview.Source = null;
        }
    }

    // ================================================================
    //  Print barcode
    // ================================================================
    private void PrintBarcode_Click(object sender, RoutedEventArgs e)
    {
        var code = _units.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u.Barcode))?.Barcode;

        if (string.IsNullOrWhiteSpace(code)) code = TxtGtin.Text;
        if (string.IsNullOrWhiteSpace(code)) code = TxtCode.Text;

        MessageBox.Show(this,
            L("MatCard.BarcodePrint", "Print barcode") + ": " + code,
            Title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ================================================================
    //  Close
    // ================================================================
    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // ================================================================
    //  Visual tree helpers
    // ================================================================
    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent == null) yield break;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is T item) yield return item;

            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }
}
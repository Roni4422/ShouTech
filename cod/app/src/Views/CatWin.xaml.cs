using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ShouTech.App.Configuration;
using ShouTech.App.Localization;
using ShouTech.App.Services;

namespace ShouTech.App.Views;

// ====================================================================
//  MatGroupNode
// ====================================================================
public sealed class MatGroupNode : INotifyPropertyChanged
{
    private string _code = "";
    private string _name = "";
    private string _nameEn = "";

    public long Id { get; set; }

    public string Code
    {
        get => _code;
        set { _code = value ?? ""; Notify(nameof(Code)); Notify(nameof(DisplayName)); }
    }

    public string Name
    {
        get => _name;
        set { _name = value ?? ""; Notify(nameof(Name)); Notify(nameof(DisplayName)); }
    }

    public string NameEn
    {
        get => _nameEn;
        set { _nameEn = value ?? ""; Notify(nameof(NameEn)); Notify(nameof(DisplayName)); }
    }

    public string? ParentCode { get; set; }
    public string? Warehouse { get; set; }
    public string Notes { get; set; } = "";
    public bool IsSalesClass { get; set; }

    public ObservableCollection<MatGroupNode> Children { get; } = new();

    public string DisplayName
    {
        get
        {
            var lang = (App.CurrentLanguageCode ?? "ar").ToLowerInvariant();
            if (lang.StartsWith("ar", StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(Name) ? NameEn : Name;
            return string.IsNullOrWhiteSpace(NameEn) ? Name : NameEn;
        }
    }

    public Visibility SalesStarVisibility =>
        IsSalesClass ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Notify(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

// ====================================================================
//  CatWin — Category-classes editor
// ====================================================================
public partial class CatWin : Window
{
    private readonly ObservableCollection<MatGroupNode> _roots = new();

    private List<MatRepo.MatGroupRec> _cache = new();
    private MatGroupNode? _selected;
    private bool _isEditing;
    private bool _isNew;
    private long _currentId;

    private static readonly string CatPrefsFile =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ShouTech", "ERP", "catwin.json");

    private static readonly string LogFile =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log", "log.log");

    private static readonly JsonSerializerOptions CatPrefsJson =
        new() { WriteIndented = true };

    private static void LogError(string context, Exception ex)
    {
        try
        {
            var dir = Path.GetDirectoryName(LogFile);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            File.AppendAllText(LogFile,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [CatWin] [{context}] " +
                $"{ex.GetType().Name}: {ex.Message}\r\n{ex.StackTrace}\r\n\r\n");
        }
        catch { }
    }

    public CatWin()
    {
        InitializeComponent();

        RestoreWindowState();

        ApplyDirection();
        // الألوان تأتي من ملف الثيم المركزي عبر {DynamicResource ...}

        LoadGroups();
        SetEditMode(false);
        UpdateStatusBar();

        Closing += (_, _) => SaveWindowState();

        try
        {
            AppServiceHost.Localization.LanguageChanged += OnLanguageChanged;
            Closed += (_, _) =>
            {
                try { AppServiceHost.Localization.LanguageChanged -= OnLanguageChanged; }
                catch { }
            };
        }
        catch { }

        try
        {
            if (Owner == null)
            {
                var main = System.Windows.Application.Current?.MainWindow;
                if (main != null && main != this)
                    Owner = main;
            }
        }
        catch { }
    }

    private void ApplyDirection()
    {
        try
        {
            var lang = App.CurrentLanguageCode ?? "ar";
            bool isRtl = lang.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

            FlowDirection = isRtl
                ? FlowDirection.RightToLeft
                : FlowDirection.LeftToRight;

            Title = Loc.Get("Inventory.CategoryCard", "Category Classes");
        }
        catch (Exception ex) { LogError(nameof(ApplyDirection), ex); }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        try
        {
            Dispatcher.Invoke(() =>
            {
                ApplyDirection();
                BuildTree();
                UpdateParentCombo();
                if (_selected != null)
                    PopulateFields(_selected);
            });
        }
        catch (Exception ex) { LogError(nameof(OnLanguageChanged), ex); }
    }

    // ================================================================
    //  Window state
    // ================================================================
    private sealed class CatPrefs
    {
        public double Width { get; set; } = 820;
        public double Height { get; set; } = 580;
        public double Left { get; set; }
        public double Top { get; set; }
    }

    private void RestoreWindowState()
    {
        try
        {
            if (!File.Exists(CatPrefsFile)) return;

            var json = File.ReadAllText(CatPrefsFile);
            if (string.IsNullOrWhiteSpace(json)) return;

            var prefs = JsonSerializer.Deserialize<CatPrefs>(json);
            if (prefs == null) return;

            if (prefs.Width is >= 400 and <= 4000) Width = prefs.Width;
            if (prefs.Height is >= 300 and <= 3000) Height = prefs.Height;

            if (double.IsFinite(prefs.Left) &&
                double.IsFinite(prefs.Top) &&
                IsOnScreen(prefs.Left, prefs.Top, Width, Height))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = prefs.Left;
                Top  = prefs.Top;
            }
        }
        catch (Exception ex) { LogError(nameof(RestoreWindowState), ex); }
    }

    private void SaveWindowState()
    {
        try
        {
            var prefs = new CatPrefs();

            if (WindowState == WindowState.Normal)
            {
                prefs.Width = Width;
                prefs.Height = Height;
                prefs.Left = Left;
                prefs.Top = Top;
            }
            else if (RestoreBounds.Width > 0)
            {
                prefs.Width = RestoreBounds.Width;
                prefs.Height = RestoreBounds.Height;
                prefs.Left = RestoreBounds.Left;
                prefs.Top = RestoreBounds.Top;
            }

            var dir = Path.GetDirectoryName(CatPrefsFile);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            File.WriteAllText(CatPrefsFile,
                JsonSerializer.Serialize(prefs, CatPrefsJson));
        }
        catch (Exception ex) { LogError(nameof(SaveWindowState), ex); }
    }

    private static bool IsOnScreen(double left, double top, double w, double h)
    {
        if (!double.IsFinite(left) || !double.IsFinite(top) ||
            !double.IsFinite(w) || !double.IsFinite(h)) return false;

        var vl = SystemParameters.VirtualScreenLeft;
        var vt = SystemParameters.VirtualScreenTop;
        var vw = SystemParameters.VirtualScreenWidth;
        var vh = SystemParameters.VirtualScreenHeight;

        return left >= vl && top >= vt &&
               left + w <= vl + vw &&
               top + h <= vt + vh;
    }

    // ================================================================
    //  Status bar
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
    //  Data loading
    // ================================================================
    private void LoadGroups()
    {
        try { _cache = MatRepo.LoadGroups(); }
        catch (Exception ex)
        {
            LogError(nameof(LoadGroups), ex);
            _cache = new();
        }

        BuildTree();
        UpdateParentCombo();
    }

    private void BuildTree()
    {
        _roots.Clear();

        var nodes = _cache
            .Where(x => !x.IsDeleted)
            .Select(x => new MatGroupNode
            {
                Id = x.Id,
                Code = x.Code ?? "",
                Name = x.Name ?? "",
                NameEn = x.NameEn ?? "",
                ParentCode = x.ParentCode,
                Warehouse = x.Warehouse,
                Notes = x.Notes ?? "",
                IsSalesClass = x.IsSalesClass
            })
            .ToList();

        var byCode = nodes
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var n in nodes)
        {
            if (!string.IsNullOrWhiteSpace(n.ParentCode) &&
                byCode.TryGetValue(n.ParentCode!, out var parent) &&
                parent != n)
            {
                parent.Children.Add(n);
            }
            else
            {
                _roots.Add(n);
            }
        }

        TvGroups.ItemsSource = _roots;
    }

    private void UpdateParentCombo()
    {
        var list = new List<string> { "" };
        list.AddRange(_cache
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .Select(x =>
            {
                var n = string.IsNullOrWhiteSpace(x.Name) ? x.NameEn : x.Name;
                return string.IsNullOrWhiteSpace(n) ? x.Code : x.Code + " - " + n;
            }));

        CmbParent.ItemsSource = list;
    }

    // ================================================================
    //  Tree selection
    // ================================================================
    private void TvGroups_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        try
        {
            if (e.NewValue is MatGroupNode node)
            {
                _selected = node;
                PopulateFields(node);
                SetEditMode(false);
                UpdateChildrenList(node);
            }
        }
        catch (Exception ex) { LogError(nameof(TvGroups_SelectedItemChanged), ex); }
    }

    private void PopulateFields(MatGroupNode node)
    {
        _currentId = node.Id;
        _isNew = false;

        TxtCode.Text = node.Code;
        TxtName.Text = node.Name;
        TxtNameEn.Text = node.NameEn;
        TxtNotes.Text = node.Notes;
        ChkSalesClass.IsChecked = node.IsSalesClass;

        SetComboByValue(CmbParent, node.ParentCode);
        SetComboByValue(CmbWarehouse, node.Warehouse);

        TxtMeta.Text = "ID: " + node.Id;
    }

    private void UpdateChildrenList(MatGroupNode node)
    {
        LstChildren.ItemsSource = node.Children.ToList();
    }

    private void LstChildren_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstChildren.SelectedItem is MatGroupNode child)
        {
            var treeItem = FindTreeViewItem(TvGroups, child);
            if (treeItem != null)
            {
                treeItem.IsSelected = true;
                treeItem.BringIntoView();
            }
        }
    }

    private static TreeViewItem? FindTreeViewItem(ItemsControl parent, object target)
    {
        if (parent == null) return null;

        foreach (var item in parent.Items)
        {
            var container = parent.ItemContainerGenerator.ContainerFromItem(item) as TreeViewItem;
            if (container == null) continue;

            if (item == target) return container;
            container.IsExpanded = true;

            var child = FindTreeViewItem(container, target);
            if (child != null) return child;
        }
        return null;
    }

    // ================================================================
    //  Filter
    // ================================================================
    private void TxtFilter_TextChanged(object sender, TextChangedEventArgs e)
    {
        var q = TxtFilter.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(q))
        {
            TvGroups.ItemsSource = _roots;
            return;
        }

        var flat = FlattenTree(_roots)
            .Where(n =>
                (n.Code?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (n.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (n.NameEn?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToList();

        TvGroups.ItemsSource = flat;
    }

    private static IEnumerable<MatGroupNode> FlattenTree(IEnumerable<MatGroupNode> roots)
    {
        foreach (var n in roots)
        {
            yield return n;
            foreach (var c in FlattenTree(n.Children)) yield return c;
        }
    }

    // ================================================================
    //  Edit mode
    // ================================================================
    private void SetEditMode(bool editing)
    {
        _isEditing = editing;

        TxtName.IsReadOnly = !editing;
        TxtNameEn.IsReadOnly = !editing;
        TxtNotes.IsReadOnly = !editing;
        CmbParent.IsEnabled = editing;
        CmbWarehouse.IsEnabled = editing;
        ChkSalesClass.IsEnabled = editing;

        TxtCode.IsReadOnly = !_isNew;

        BtnSave.IsEnabled = editing;
        BtnCancel.IsEnabled = editing;
        BtnEdit.IsEnabled = !editing && _currentId != 0;
        BtnDelete.IsEnabled = !editing && _currentId != 0;
        BtnNew.IsEnabled = !editing;
        BtnNewItem.IsEnabled = !editing;
    }

    // ================================================================
    //  Commands
    // ================================================================
    private void New_Click(object sender, RoutedEventArgs e)
    {
        _isNew = true;
        _currentId = 0;
        _selected = null;

        try { TxtCode.Text = MatRepo.NextGroupCode(); }
        catch { TxtCode.Text = "0001"; }

        TxtName.Clear();
        TxtNameEn.Clear();
        TxtNotes.Clear();
        ChkSalesClass.IsChecked = false;
        CmbParent.SelectedIndex = 0;
        CmbWarehouse.SelectedIndex = -1;
        TxtMeta.Text = "";

        SetEditMode(true);
        TxtCode.IsReadOnly = false;
        TxtName.Focus();
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (_currentId == 0) return;
        SetEditMode(true);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_isNew)
        {
            if (_selected != null) PopulateFields(_selected);
            else ClearFields();

            SetEditMode(false);
            _isNew = false;
        }
        else if (_selected != null)
        {
            PopulateFields(_selected);
            SetEditMode(false);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!_isEditing) return;

        if (string.IsNullOrWhiteSpace(TxtCode.Text) ||
            string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show(this,
                Loc.Get("MatGroup.ErrRequired", "Code and name are required."),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var rec = new MatRepo.MatGroupRec
            {
                Id = _currentId,
                Code = TxtCode.Text.Trim(),
                Name = TxtName.Text.Trim(),
                NameEn = TxtNameEn.Text.Trim(),
                ParentCode = ExtractCode(CmbParent.Text),
                Warehouse = string.IsNullOrWhiteSpace(CmbWarehouse.Text)
                    ? null : CmbWarehouse.Text.Trim(),
                Notes = TxtNotes.Text.Trim(),
                IsSalesClass = ChkSalesClass.IsChecked == true
            };

            var saved = MatRepo.SaveGroup(rec, _isNew);
            _isNew = false;
            _currentId = saved.Id;

            LoadGroups();

            MessageBox.Show(this,
                Loc.Get("MatGroup.Saved", "Class saved successfully."),
                Title, MessageBoxButton.OK, MessageBoxImage.Information);

            SetEditMode(false);
        }
        catch (Exception ex)
        {
            LogError(nameof(Save_Click), ex);
            MessageBox.Show(this, ex.Message, Title,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_currentId == 0) return;

        if (_selected != null && _selected.Children.Count > 0)
        {
            MessageBox.Show(this,
                Loc.Get("MatGroup.ErrHasChildren",
                    "Cannot delete: this class has sub-classes."),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (MessageBox.Show(this,
                Loc.Get("MatGroup.ConfirmDelete", "Delete this class?"),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes)
            return;

        try
        {
            MatRepo.SoftDeleteGroup(_currentId);
            LoadGroups();
            ClearFields();
            SetEditMode(false);
        }
        catch (Exception ex)
        {
            LogError(nameof(Delete_Click), ex);
            MessageBox.Show(this, ex.Message, Title,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void NewItem_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedCode = _selected?.Code ?? ExtractCode(CmbParent.Text);

            var w = new MatCard
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            try
            {
                var prop = typeof(MatCard).GetProperty(
                    "InitialGroupCode",
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Instance);

                if (prop != null && !string.IsNullOrWhiteSpace(selectedCode))
                    prop.SetValue(w, selectedCode);
            }
            catch { }

            w.Show();
        }
        catch (Exception ex) { LogError(nameof(NewItem_Click), ex); }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        var count = _cache.Count(x => !x.IsDeleted);
        MessageBox.Show(this,
            Loc.Get("MatGroup.PrintHint", "Print class list") + ": " +
            count.ToString(CultureInfo.InvariantCulture),
            Title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ================================================================
    //  Helpers
    // ================================================================
    private void ClearFields()
    {
        _currentId = 0;
        _selected = null;
        TxtCode.Clear();
        TxtName.Clear();
        TxtNameEn.Clear();
        TxtNotes.Clear();
        ChkSalesClass.IsChecked = false;
        CmbParent.SelectedIndex = 0;
        CmbWarehouse.SelectedIndex = -1;
        LstChildren.ItemsSource = null;
        TxtMeta.Text = "";
    }

    private static void SetComboByValue(ComboBox combo, string? value)
    {
        if (combo == null) return;
        if (string.IsNullOrWhiteSpace(value)) { combo.SelectedIndex = 0; return; }

        foreach (var item in combo.Items)
        {
            var s = item?.ToString() ?? "";
            if (string.Equals(s, value, StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith(value + " -", StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        combo.Text = value;
    }

    private static string? ExtractCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var v = text.Trim();
        var i = v.IndexOf(" -", StringComparison.Ordinal);
        return i > 0 ? v[..i].Trim() : v;
    }
}
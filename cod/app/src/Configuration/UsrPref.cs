// ========================================================================
// FILE: Configuration/UsrPref.cs
// PROJECT: SHOUTECH ERP V10 - User Preferences & Window Persistence
// FRAMEWORK: .NET 8.0 / C# 12 (WPF)
// ========================================================================

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using ShouTech.App.Services;


namespace ShouTech.App.Configuration;

/// <summary>
/// إدارة تفضيلات وحالة واجهة المستخدم.
/// Handles UI preferences, language, accent color, and window state.
/// </summary>
public sealed class UsrPref
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private static readonly string _path = AppPaths.UserPrefs;

    // ================================================================
    //  Language
    // ================================================================

    /// <summary>رمز اللغة المفضلة للمستخدم (ar, en, fr, tr).</summary>
    public string Lang { get; set; } = LanguageDirectionService.DefaultLanguageCode;

    /// <summary>هل اختار المستخدم اللغة يدوياً؟</summary>
    public bool LangSet { get; set; }

    /// <summary>
    /// لون Accent الرئيسي للبرنامج.
    /// القيم المتاحة: gray, blue, green, red, purple, teal, amber, orange, pink
    /// </summary>
    public string AccentColor { get; set; } = "gray";

    // ================================================================
    //  Display
    // ================================================================

    /// <summary>حجم الخط الأساسي للواجهة (11-16).</summary>
    public double FontSize { get; set; } = 13;

    /// <summary>الوضع المضغوط: يقلل ارتفاع الصفوف والمسافات.</summary>
    public bool CompactMode { get; set; }

    /// <summary>إظهار شريط الأدوات في النافذة الرئيسية.</summary>
    public bool ShowToolBar { get; set; } = true;

    /// <summary>إظهار شريط الحالة السفلي.</summary>
    public bool ShowStatusBar { get; set; } = true;

    /// <summary>تشغيل تأثيرات الظل والحركات (قد يكون بطيئاً على الأجهزة القديمة).</summary>
    public bool EnableAnimations { get; set; } = true;

    // ================================================================
    //  Formatting
    // ================================================================

    /// <summary>
    /// صيغة التاريخ: "System", "ISO" (yyyy-MM-dd), "US" (MM/dd/yyyy), "EU" (dd/MM/yyyy)
    /// </summary>
    public string DateFormat { get; set; } = "System";

    /// <summary>
    /// تنسيق الأرقام: "System", "Western" (1234.56), "Arabic" (١٢٣٤٫٥٦)
    /// </summary>
    public string NumberFormat { get; set; } = "Western";

    /// <summary>عدد الخانات العشرية الافتراضي في المبالغ.</summary>
    public int DecimalPlaces { get; set; } = 2;

    /// <summary>الفاصل الافتراضي لآلاف الأرقام.</summary>
    public string ThousandSeparator { get; set; } = ",";

    // ================================================================
    //  Behavior
    // ================================================================

    /// <summary>تأكيد قبل إغلاق البرنامج.</summary>
    public bool ConfirmOnExit { get; set; } = true;

    /// <summary>تأكيد قبل حذف أي سجل.</summary>
    public bool ConfirmOnDelete { get; set; } = true;

    /// <summary>حفظ تلقائي كل N دقيقة (0 = معطّل).</summary>
    public int AutoSaveIntervalMinutes { get; set; } = 5;

    /// <summary>تفعيل الإكمال التلقائي في الحقول.</summary>
    public bool EnableAutoComplete { get; set; } = true;

    /// <summary>التركيز التلقائي على أول حقل عند فتح نافذة جديدة.</summary>
    public bool AutoFocusFirstField { get; set; } = true;

    /// <summary>إظهار التلميحات (ToolTips).</summary>
    public bool ShowToolTips { get; set; } = true;

    /// <summary>مدة قفل الشاشة التلقائي بالدقائق (0 = معطّل).</summary>
    public int AutoLockMinutes { get; set; }

    // ================================================================
    //  Startup
    // ================================================================

    /// <summary>فتح آخر شركة استُخدمت تلقائياً عند بدء التشغيل.</summary>
    public bool AutoOpenLastCompany { get; set; } = true;

    /// <summary>حفظ كلمة المرور (اختياري — غير موصى به).</summary>
    public bool RememberPassword { get; set; }

    /// <summary>إخفاء شاشة البداية عند التشغيل التالي.</summary>
    public bool SkipSplash { get; set; }

    /// <summary>True after the first company is created in the Setup Wizard.</summary>
    public bool CompanySetupComplete { get; set; }

    // ================================================================
    //  Window State
    // ================================================================

    /// <summary>عرض النافذة الافتراضي بالبكسل.</summary>
    public double WinW { get; set; } = 1400;

    /// <summary>ارتفاع النافذة الافتراضي بالبكسل.</summary>
    public double WinH { get; set; } = 900;

    /// <summary>الموقع الأفقي للنافذة.</summary>
    public double WinL { get; set; }

    /// <summary>الموقع الرأسي للنافذة.</summary>
    public double WinT { get; set; }

    /// <summary>حالة النافذة (Maximized / Normal).</summary>
    public WindowState WinState { get; set; } = WindowState.Maximized;

    /// <summary>التبويب الأخير المحدد قبل الإغلاق.</summary>
    public string LastTab { get; set; } = "File";

    // ================================================================
    //  Recent Items
    // ================================================================

    /// <summary>آخر 10 شركات تم فتحها (رموز).</summary>
    public List<string> RecentCompanies { get; set; } = new();

    /// <summary>آخر 10 مواد تم فتحها (رموز).</summary>
    public List<string> RecentMaterials { get; set; } = new();

    /// <summary>آخر 10 مستندات (فواتير/سندات).</summary>
    public List<string> RecentDocuments { get; set; } = new();
	
	/// <summary>
	/// Determines whether the username field should be hidden on the next login.
	/// </summary>
	public bool HideUsernameOnNextLaunch { get; set; }

    // ================================================================
    //  Load / Save
    // ================================================================

    public static UsrPref Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                string json = File.ReadAllText(_path);
                var prefs = JsonSerializer.Deserialize<UsrPref>(json, _jsonOptions);
                if (prefs != null)
                {
                    prefs.Normalize();
                    return prefs;
                }
            }
        }
        catch
        {
            // Fallback to defaults silently.
        }

        var fresh = new UsrPref();
        fresh.Normalize();
        return fresh;
    }
	
    public void Save()
    {
        try
        {
            Normalize();

            string? directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            string json = JsonSerializer.Serialize(this, _jsonOptions);
            File.WriteAllText(_path, json);
        }
        catch
        {
            // Ignore write errors during unexpected shutdown.
        }
    }

    // ================================================================
    //  Normalize — تصحيح القيم الشاذة
    // ================================================================

    private void Normalize()
    {
        // Language
        if (string.IsNullOrWhiteSpace(Lang)) Lang = "ar";

        // Accent
        var validAccents = new[]
        {
            "gray", "blue", "green", "red", "purple",
            "teal", "amber", "orange", "pink"
        };

        if (string.IsNullOrWhiteSpace(AccentColor))
            AccentColor = "gray";

        AccentColor = AccentColor.Trim().ToLowerInvariant();

        bool valid = false;
        foreach (var a in validAccents)
            if (a == AccentColor) { valid = true; break; }

        if (!valid) AccentColor = "gray";

        // Font size
        if (FontSize < 10) FontSize = 10;
        if (FontSize > 20) FontSize = 20;

        // Decimal places
        if (DecimalPlaces < 0) DecimalPlaces = 0;
        if (DecimalPlaces > 6) DecimalPlaces = 6;

        // AutoSave
        if (AutoSaveIntervalMinutes < 0) AutoSaveIntervalMinutes = 0;
        if (AutoSaveIntervalMinutes > 120) AutoSaveIntervalMinutes = 120;

        // AutoLock
        if (AutoLockMinutes < 0) AutoLockMinutes = 0;
        if (AutoLockMinutes > 480) AutoLockMinutes = 480;

        // Window
        if (WinW < 800) WinW = 800;
        if (WinH < 600) WinH = 600;
        if (WinW > 10000) WinW = 10000;
        if (WinH > 10000) WinH = 10000;

        // DateFormat
        var validDateFormats = new[] { "System", "ISO", "US", "EU" };
        valid = false;
        foreach (var f in validDateFormats) if (f == DateFormat) { valid = true; break; }
        if (!valid) DateFormat = "System";

        // NumberFormat
        var validNumberFormats = new[] { "System", "Western", "Arabic" };
        valid = false;
        foreach (var f in validNumberFormats) if (f == NumberFormat) { valid = true; break; }
        if (!valid) NumberFormat = "Western";

        // ThousandSeparator
        if (string.IsNullOrEmpty(ThousandSeparator))
            ThousandSeparator = ",";

        // Recent lists — max 10
        RecentCompanies ??= new List<string>();
        RecentMaterials ??= new List<string>();
        RecentDocuments ??= new List<string>();

        TrimRecent(RecentCompanies);
        TrimRecent(RecentMaterials);
        TrimRecent(RecentDocuments);
    }

    private static void TrimRecent(List<string> list)
    {
        const int max = 10;
        while (list.Count > max)
            list.RemoveAt(list.Count - 1);

        // Remove empty/duplicates
        list.RemoveAll(string.IsNullOrWhiteSpace);
    }

    // ================================================================
    //  Recent Items Helper
    // ================================================================

    /// <summary>
    /// يضيف عنصراً للقائمة في المقدمة مع إزالة التكرار.
    /// </summary>
    public static void PushRecent(List<string> list, string value)
    {
        if (list == null || string.IsNullOrWhiteSpace(value)) return;
        value = value.Trim();

        list.RemoveAll(x =>
            string.Equals(x, value, StringComparison.OrdinalIgnoreCase));

        list.Insert(0, value);

        while (list.Count > 10)
            list.RemoveAt(list.Count - 1);
    }

    // ================================================================
    //  Window State
    // ================================================================

    public void ApplyToWindow(Window win)
    {
        if (win is null) return;

        if (WinState != WindowState.Maximized)
        {
            if (WinW > 100) win.Width = WinW;
            if (WinH > 100) win.Height = WinH;

            if (IsPositionOnScreen(WinL, WinT, win.Width, win.Height))
            {
                win.Left = WinL;
                win.Top = WinT;
            }
        }

        win.WindowState = WinState == WindowState.Minimized
            ? WindowState.Normal
            : WinState;

        LanguageDirectionService.ApplyToWindow(win, Lang);
    }

    public void SaveFromWindow(Window win)
    {
        if (win is null) return;

        if (win.WindowState == WindowState.Normal)
        {
            WinW = win.Width;
            WinH = win.Height;
            WinL = win.Left;
            WinT = win.Top;
        }
        else if (win.RestoreBounds != Rect.Empty)
        {
            WinW = win.RestoreBounds.Width;
            WinH = win.RestoreBounds.Height;
            WinL = win.RestoreBounds.Left;
            WinT = win.RestoreBounds.Top;
        }

        WinState = win.WindowState == WindowState.Minimized
            ? WindowState.Normal
            : win.WindowState;
    }

	public string? RememberedUsername { get; set; }
	
    private static bool IsPositionOnScreen(
        double left, double top, double width, double height)
    {
        double virtualLeft = SystemParameters.VirtualScreenLeft;
        double virtualTop = SystemParameters.VirtualScreenTop;
        double virtualWidth = SystemParameters.VirtualScreenWidth;
        double virtualHeight = SystemParameters.VirtualScreenHeight;

        return left >= virtualLeft &&
               top >= virtualTop &&
               (left + width) <= (virtualLeft + virtualWidth) &&
               (top + height) <= (virtualTop + virtualHeight);
    }
}
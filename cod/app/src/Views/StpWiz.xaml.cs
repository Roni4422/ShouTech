using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ShouTech.App.Common;
using ShouTech.App.Configuration;
using ShouTech.App.Services;

namespace ShouTech.App.Views
{
    public enum StpWizMode
    {
        FirstRun,
        NewCompany
    }

    public partial class StpWiz : Window
    {
        #region Constants and Fields

        private const int MinStep = 1;
        private const int MaxStep = 6;

        private readonly StpWizMode _mode;
        private readonly DispatcherTimer _autoProgressTimer;

        private int _currentStep = MinStep;
        private bool _isSaving;
        private bool _isUserInteracted;
        private bool _isCheckingPasswordAvailability;
        private bool _langUserTouched;
        private bool _syncingLanguageCombo;

        #endregion

        #region Public Properties

        public bool IsSaving => _isSaving;

        public bool CompletedSuccessfully { get; private set; }

        public string? CreatedCompanyCode { get; private set; }

        #endregion

        #region Constructors

        public StpWiz(StpWizMode mode, Window? owner = null)
        {
            _mode = mode;

            InitializeComponent();

            ConfigureOwnership(owner);

            SourceInitialized += (_, _) => ApplyCustomTitleBarColor();

            NumberSubstitution.SetSubstitution(
                this,
                NumberSubstitutionMethod.European);

            InitializeWizardUi();
            LoadDefaults();
            SyncLanguageComboWithApp();
            ApplyModeTexts();
            ApplyWizardLocalization();

            _autoProgressTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(3.0)
            };

            _autoProgressTimer.Tick += AutoProgressTimer_Tick;

            RegisterEventHandlers();
            UpdateStepUi();

            Loaded += async (_, __) =>
            {
                ApplyWizardLocalization();

                if (_mode == StpWizMode.NewCompany)
                {
                    await PopulateManagedStoragePathsAsync();
                }
            };

            if (_mode == StpWizMode.FirstRun)
            {
                _autoProgressTimer.Start();
            }

            if (_mode == StpWizMode.NewCompany)
            {
                Title = "New company — ShouTech ERP";
            }
        }

        #endregion

        #region Window Configuration

        private void ConfigureOwnership(Window? explicitOwner)
        {
            if (explicitOwner != null &&
                explicitOwner != this &&
                explicitOwner.IsVisible)
            {
                Owner = explicitOwner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                var fallbackOwner =
                    System.Windows.Application.Current?.MainWindow ??
                    GetActiveWindow();

                if (fallbackOwner != null &&
                    fallbackOwner != this &&
                    fallbackOwner.IsVisible)
                {
                    Owner = fallbackOwner;
                    WindowStartupLocation =
                        WindowStartupLocation.CenterOwner;
                }
                else
                {
                    WindowStartupLocation =
                        WindowStartupLocation.CenterScreen;
                }
            }

            ShowInTaskbar = true;
        }

        private static Window? GetActiveWindow()
        {
            var app = System.Windows.Application.Current;

            if (app == null)
            {
                return null;
            }

            return app.Windows
                .OfType<Window>()
                .FirstOrDefault(w => w.IsActive && w.IsVisible);
        }

        #endregion

        #region Native Window Styling

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd,
            int attr,
            ref int attrValue,
            int attrSize);

        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        private void ApplyCustomTitleBarColor()
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;

                if (hwnd == IntPtr.Zero)
                {
                    return;
                }

                // #607D8B in BGR format.
                int captionColor = 0x8B7D60;

                var result = DwmSetWindowAttribute(
                    hwnd,
                    DWMWA_CAPTION_COLOR,
                    ref captionColor,
                    sizeof(int));

                if (result != 0)
                {
                    return;
                }

                // Use white title bar text.
                int textColor = 0xFFFFFF;

                result = DwmSetWindowAttribute(
                    hwnd,
                    DWMWA_TEXT_COLOR,
                    ref textColor,
                    sizeof(int));

                if (result != 0)
                {
                    return;
                }
            }
            catch
            {
                // Native title bar styling is optional.
            }
        }

        #endregion

        #region Initialization

        private void InitializeWizardUi()
        {
            cmbCurrency.ItemsSource = ArabCurr.All;
            cmbCurrency.SelectedIndex = 0;

            if (cmbCoaTemplate != null)
            {
                cmbCoaTemplate.ItemsSource = CoaTemplateItem.All;
                cmbCoaTemplate.DisplayMemberPath =
                    nameof(CoaTemplateItem.Display);
                cmbCoaTemplate.SelectedValuePath =
                    nameof(CoaTemplateItem.Code);
                cmbCoaTemplate.SelectedIndex = 0;
            }

            if (txtDefaultWarehouse != null &&
                string.IsNullOrWhiteSpace(txtDefaultWarehouse.Text))
            {
                txtDefaultWarehouse.Text = "Main Warehouse";
            }

            var currentYear = DateTime.Today.Year;

            dpFiscalStart.SelectedDate =
                new DateTime(currentYear, 1, 1);

            dpFiscalEnd.SelectedDate =
                new DateTime(currentYear, 12, 31);

            UpdateFiscalHint();
        }

        /// <summary>
        /// Defines the available chart of accounts templates.
        /// </summary>
        private sealed class CoaTemplateItem
        {
            public string Code { get; init; } = "";

            public string Display { get; init; } = "";

            public static IReadOnlyList<CoaTemplateItem> All { get; } =
                new[]
                {
                    new CoaTemplateItem
                    {
                        Code = "SIMPLE",
                        Display = "Simple — Small business"
                    },
                    new CoaTemplateItem
                    {
                        Code = "JO",
                        Display = "Jordan — Sales tax"
                    },
                    new CoaTemplateItem
                    {
                        Code = "SA",
                        Display = "Saudi Arabia — VAT"
                    },
                    new CoaTemplateItem
                    {
                        Code = "AE",
                        Display = "United Arab Emirates — VAT"
                    },
                    new CoaTemplateItem
                    {
                        Code = "EG",
                        Display = "Egypt — VAT"
                    },
                    new CoaTemplateItem
                    {
                        Code = "SY",
                        Display = "Syria — General accounting"
                    },
                    new CoaTemplateItem
                    {
                        Code = "EU",
                        Display = "Europe — Professional accounting"
                    }
                };
        }

        private void RegisterEventHandlers()
        {
            btnCancel.Click += BtnCancel_Click;
            btnBack.Click += BtnBack_Click;
            btnNext.Click += BtnNext_Click;
            btnFinish.Click += BtnFinish_Click;

            if (cmbLanguageCode != null)
            {
                cmbLanguageCode.SelectionChanged += (_, _) =>
                {
                    if (_syncingLanguageCombo)
                    {
                        return;
                    }

                    _langUserTouched = true;
                    ApplyWizardLocalization();
                };
            }

            dpFiscalStart.SelectedDateChanged +=
                (_, _) => UpdateFiscalHint();

            dpFiscalEnd.SelectedDateChanged +=
                (_, _) => UpdateFiscalHint();

            txtAdminUser.TextChanged +=
                TxtAdminUser_TextChanged;

            txtAdminPassword.PasswordChanged +=
                TxtAdminPassword_PasswordChanged;

            PreviewMouseDown +=
                (_, _) => StopAutoProgressOnUserAction();

            PreviewKeyDown +=
                StpWiz_PreviewKeyDown;
        }

        private void LoadDefaults()
        {
            if (_mode == StpWizMode.FirstRun)
            {
                txtCompanyName.Text = "ShouTech Software Solutions";
                txtCompanyNameEn.Text = "ShouTech Solutions";
                txtTaxNumber.Text = "123456789";
                txtEmail.Text = "info@shoutech.com";
                txtWebsite.Text = "https://shoutech.com";
                txtPhone.Text = "+963111234567";
                txtMobile.Text = "+963944123456";
                txtAddressLine1.Text = "Damascus - Al Midan";
                txtAddressLine2.Text = "Al Midan Corniche Street";
                txtCity.Text = "Damascus";
                txtCountry.Text = "Syria";
                txtLicense.Text = "TR-2026-001";
                txtNotes.Text =
                    "Sample company created by the initial setup wizard.";

                txtAdminUser.Text = string.Empty;
                txtAdminFullName.Text = "System Administrator";
                txtAdminPassword.Password = string.Empty;
                txtAdminPasswordConfirm.Password = string.Empty;

                txtDbPath.Text =
                    @"C:\ShouTech\Data\Database";

                txtAltDbPath.Text =
                    @"C:\ShouTech\Data\Alternate";

                txtBkpPath.Text =
                    @"C:\ShouTech\Backup";

                txtAltBkpPath.Text =
                    @"C:\ShouTech\Backup\Alternate";

                return;
            }

            txtCompanyName.Text = string.Empty;
            txtCompanyNameEn.Text = string.Empty;
            txtTaxNumber.Text = string.Empty;
            txtEmail.Text = string.Empty;
            txtWebsite.Text = string.Empty;
            txtPhone.Text = string.Empty;
            txtMobile.Text = string.Empty;
            txtAddressLine1.Text = string.Empty;
            txtAddressLine2.Text = string.Empty;
            txtCity.Text = string.Empty;
            txtCountry.Text = string.Empty;
            txtLicense.Text = string.Empty;
            txtNotes.Text = string.Empty;

            txtAdminUser.Text = string.Empty;
            txtAdminFullName.Text = string.Empty;
            txtAdminPassword.Password = string.Empty;
            txtAdminPasswordConfirm.Password = string.Empty;

            txtDbPath.Text = string.Empty;
            txtAltDbPath.Text = string.Empty;
            txtBkpPath.Text = string.Empty;
            txtAltBkpPath.Text = string.Empty;

            if (_mode == StpWizMode.NewCompany)
            {
                _ = PopulateManagedStoragePathsAsync();
            }
        }

        #endregion

        #region Language Handling

        private void SyncLanguageComboWithApp()
        {
            try
            {
                if (cmbLanguageCode == null)
                {
                    return;
                }

                var appLang =
                    NormalizeLang(
                        ShouTech.App.App.CurrentLanguageCode);

                ComboBoxItem? best = null;
                ComboBoxItem? fallback = null;

                foreach (var item in
                    cmbLanguageCode.Items.OfType<ComboBoxItem>())
                {
                    var tag =
                        NormalizeLang(item.Tag?.ToString());

                    if (string.IsNullOrEmpty(tag))
                    {
                        continue;
                    }

                    if (tag == appLang)
                    {
                        best = item;
                        break;
                    }

                    if (fallback == null &&
                        tag.StartsWith(
                            appLang,
                            StringComparison.Ordinal))
                    {
                        fallback = item;
                    }
                }

                _syncingLanguageCombo = true;

                try
                {
                    cmbLanguageCode.SelectedItem =
                        best ??
                        fallback ??
                        cmbLanguageCode.Items
                            .OfType<ComboBoxItem>()
                            .FirstOrDefault();
                }
                finally
                {
                    _syncingLanguageCombo = false;
                }

                // Follow the application language until the user
                // explicitly changes the language selector.
                _langUserTouched = false;
            }
            catch
            {
            }
        }

        private static string NormalizeLang(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return "ar";
            }

            code = code
                .Trim()
                .ToLowerInvariant()
                .Replace('_', '-');

            if (code.StartsWith(
                "en",
                StringComparison.Ordinal))
            {
                return "en";
            }

            if (code.StartsWith(
                "fr",
                StringComparison.Ordinal))
            {
                return "fr";
            }

            if (code.StartsWith(
                "tr",
                StringComparison.Ordinal))
            {
                return "tr";
            }

            if (code.StartsWith(
                "ar",
                StringComparison.Ordinal))
            {
                return "ar";
            }

            return code.Split('-')[0];
        }

        private void ApplyModeTexts()
        {
            ApplyWizardLocalization();
        }

        private string Msg(
            string ar,
            string en,
            string fr,
            string tr)
        {
            return ResolveWizardLanguage() switch
            {
                "en" => en,
                "fr" => fr,
                "tr" => tr,
                _ => ar
            };
        }

        private string ResolveWizardLanguage()
        {
            // The application language is the primary language.
            // The combo box overrides it only after user interaction.
            if (_langUserTouched)
            {
                try
                {
                    var tag =
                        (cmbLanguageCode?.SelectedItem
                            as ComboBoxItem)?.Tag?.ToString();

                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        return NormalizeLang(tag);
                    }
                }
                catch
                {
                }
            }

            try
            {
                return NormalizeLang(
                    ShouTech.App.App.CurrentLanguageCode);
            }
            catch
            {
                return "ar";
            }
        }

        private static string GetStepTitle(
            int step,
            string lang)
        {
            return (step, lang) switch
            {
                (1, "en") => "Welcome",
                (1, "fr") => "Bienvenue",
                (1, "tr") => "Hoş geldiniz",
                (1, _) => "مقدمة وترحيب",

                (2, "en") => "Company identity",
                (2, "fr") => "Identité de la société",
                (2, "tr") => "Şirket kimliği",
                (2, _) => "بيانات الشركة والهوية",

                (3, "en") => "Fiscal year",
                (3, "fr") => "Exercice fiscal",
                (3, "tr") => "Mali yıl",
                (3, _) => "السنة المالية والمدة",

                (4, "en") => "Currency & formats",
                (4, "fr") => "Devise et formats",
                (4, "tr") => "Para birimi ve biçimler",
                (4, _) => "العملة وتنسيق الحسابات",

                (5, "en") => "Administrator account",
                (5, "fr") => "Compte administrateur",
                (5, "tr") => "Yönetici hesabı",
                (5, _) => "حساب مدير النظام",

                (6, "en") => "Storage & backup",
                (6, "fr") => "Stockage et sauvegarde",
                (6, "tr") => "Depolama ve yedekleme",
                (6, _) => "مسارات التخزين والنسخ الاحتياطي",

                (_, "en") => "Setup wizard",
                (_, "fr") => "Assistant de configuration",
                (_, "tr") => "Kurulum sihirbazı",
                _ => "معالج التهيئة"
            };
        }

        #endregion

        #region Wizard Localization

        private void ApplyWizardLocalization()
        {
            var lang = ResolveWizardLanguage();
            var isRtl = lang == "ar";

            try
            {
                FlowDirection =
                    isRtl
                        ? FlowDirection.RightToLeft
                        : FlowDirection.LeftToRight;
            }
            catch
            {
            }

            Title = lang switch
            {
                "en" => _mode == StpWizMode.NewCompany
                    ? "New company — ShouTech ERP"
                    : "Company setup — ShouTech ERP",

                "fr" => _mode == StpWizMode.NewCompany
                    ? "Nouvelle société — ShouTech ERP"
                    : "Configuration — ShouTech ERP",

                "tr" => _mode == StpWizMode.NewCompany
                    ? "Yeni şirket — ShouTech ERP"
                    : "Kurulum — ShouTech ERP",

                _ => _mode == StpWizMode.NewCompany
                    ? "إنشاء شركة جديدة — ShouTech ERP"
                    : "معالج تهيئة المؤسسة — ShouTech ERP"
            };

            txtHeaderTitle.Text = lang switch
            {
                "en" => _mode == StpWizMode.NewCompany
                    ? "New company wizard"
                    : "Organization setup wizard",

                "fr" => _mode == StpWizMode.NewCompany
                    ? "Assistant nouvelle société"
                    : "Assistant de configuration",

                "tr" => _mode == StpWizMode.NewCompany
                    ? "Yeni şirket sihirbazı"
                    : "Kurulum sihirbazı",

                _ => _mode == StpWizMode.NewCompany
                    ? "معالج إنشاء شركة جديدة"
                    : "معالج تهيئة المؤسسة"
            };

            if (_mode == StpWizMode.NewCompany)
            {
                txtPage1Title.Text = lang switch
                {
                    "en" => "Create a new company",
                    "fr" => "Créer une nouvelle société",
                    "tr" => "Yeni şirket oluştur",
                    _ => "تهيئة شركة جديدة"
                };

                txtPage1Body.Text = lang switch
                {
                    "en" =>
                        "A new company record will be created " +
                        "with an independent fiscal year, system " +
                        "administrator, and default currency to " +
                        "keep accounts and transactions separated.",

                    "fr" =>
                        "Un nouvel enregistrement de société sera " +
                        "créé avec un exercice indépendant, un " +
                        "administrateur et une devise par défaut " +
                        "afin de séparer les comptes et les transactions.",

                    "tr" =>
                        "Bağımsız mali yıl, sistem yöneticisi ve " +
                        "varsayılan para birimi ile yeni bir şirket " +
                        "kaydı oluşturulur; hesaplar ve işlemler ayrılır.",

                    _ =>
                        "سيتم إنشاء سجل كينونة جديدة مع سنة مالية " +
                        "مستقلة ومدير نظام وعملة افتراضية لضمان " +
                        "فصل الحسابات والمعاملات."
                };

                txtPage1Hint.Text = lang switch
                {
                    "en" =>
                        "Enter the required data carefully. " +
                        "Click Next to continue.",

                    "fr" =>
                        "Saisissez les données requises avec soin. " +
                        "Cliquez sur Suivant pour continuer.",

                    "tr" =>
                        "Gerekli verileri dikkatle girin. " +
                        "Devam için İleri'ye tıklayın.",

                    _ =>
                        "يرجى إدخال البيانات المطلوبة بدقة. " +
                        "اضغط «التالي» للمتابعة."
                };
            }
            else
            {
                txtPage1Title.Text = lang switch
                {
                    "en" => "About the application",
                    "fr" => "À propos de l'application",
                    "tr" => "Uygulama hakkında",
                    _ => "معلومات عن البرنامج"
                };

                txtPage1Body.Text = lang switch
                {
                    "en" =>
                        "Welcome to ShouTech ERP. This wizard helps " +
                        "you prepare the database, the first company " +
                        "profile, and the system administrator account.",

                    "fr" =>
                        "Bienvenue dans ShouTech ERP. Cet assistant " +
                        "vous aide à préparer la base de données, le " +
                        "premier profil de société et le compte administrateur.",

                    "tr" =>
                        "ShouTech ERP'ye hoş geldiniz. Bu sihirbaz " +
                        "veritabanını, ilk şirket profilini ve sistem " +
                        "yöneticisi hesabını hazırlamanıza yardımcı olur.",

                    _ =>
                        "مرحباً بك في نظام ShouTech ERP. يرافقك هذا " +
                        "المعالج لتهيئة قاعدة البيانات، بيانات الشركة " +
                        "الأولى، وتجهيز حساب مدير النظام."
                };

                txtPage1Hint.Text = lang switch
                {
                    "en" =>
                        "Click Next to start entering organization " +
                        "and fiscal year data.",

                    "fr" =>
                        "Cliquez sur Suivant pour commencer la saisie " +
                        "des données de l'organisation et de l'exercice.",

                    "tr" =>
                        "Kurum ve mali yıl verilerini girmek için " +
                        "İleri'ye tıklayın.",

                    _ =>
                        "اضغط «التالي» للبدء بتعبئة بيانات المؤسسة " +
                        "والسنوات المالية."
                };
            }

            btnCancel.Content = lang switch
            {
                "en" => "Cancel",
                "fr" => "Annuler",
                "tr" => "İptal",
                _ => "إلغاء"
            };

            btnBack.Content = lang switch
            {
                "en" => "Back",
                "fr" => "Précédent",
                "tr" => "Geri",
                _ => "السابق"
            };

            btnNext.Content = lang switch
            {
                "en" => "Next",
                "fr" => "Suivant",
                "tr" => "İleri",
                _ => "التالي"
            };

            if (!_isSaving)
            {
                btnFinish.Content = lang switch
                {
                    "en" => "Finish",
                    "fr" => "Terminer",
                    "tr" => "Bitir",
                    _ => "إنهاء"
                };
            }

            SetText(
                "lblPage2Section",
                lang,
                "Company master data",
                "Données de la société",
                "Şirket temel verileri",
                "بيانات الشركة الأساسية");

            SetText(
                "lblCompanyNameAr",
                lang,
                "Company name (local) *",
                "Nom (local) *",
                "Şirket adı (yerel) *",
                "اسم الشركة (محلي) *");

            SetText(
                "lblCompanyNameEn",
                lang,
                "Company name (English) — optional",
                "Nom (anglais) — optionnel",
                "Şirket adı (İngilizce) — isteğe bağlı",
                "اسم الشركة (إنجليزي) — اختياري");

            SetText(
                "lblTaxNumber",
                lang,
                "Tax number — optional",
                "Numéro fiscal — optionnel",
                "Vergi numarası — isteğe bağlı",
                "الرقم الضريبي — اختياري");

            SetText(
                "lblLicense",
                lang,
                "Commercial / industrial license — optional",
                "Licence commerciale — optionnel",
                "Ticari / sınai lisans — isteğe bağlı",
                "رقم الترخيص التجاري/الصناعي — اختياري");

            SetText(
                "lblEmail",
                lang,
                "Email — optional",
                "E-mail — optionnel",
                "E-posta — isteğe bağlı",
                "البريد الإلكتروني — اختياري");

            SetText(
                "lblWebsite",
                lang,
                "Website — optional",
                "Site web — optionnel",
                "Web sitesi — isteğe bağlı",
                "الموقع الإلكتروني — اختياري");

            SetText(
                "lblAuto8",
                lang,
                "Phone — optional",
                "Téléphone — optionnel",
                "Telefon — isteğe bağlı",
                "الهاتف — اختياري");

            SetText(
                "lblAuto9",
                lang,
                "Mobile — optional",
                "Mobile — optionnel",
                "Cep telefonu — isteğe bağlı",
                "الموبايل — اختياري");

            SetText(
                "lblAuto10",
                lang,
                "Address line 1 — optional",
                "Adresse ligne 1 — optionnel",
                "Adres satırı 1 — isteğe bağlı",
                "العنوان السطر الأول — اختياري");

            SetText(
                "lblAuto11",
                lang,
                "Address line 2 — optional",
                "Adresse ligne 2 — optionnel",
                "Adres satırı 2 — isteğe bağlı",
                "العنوان السطر الثاني — اختياري");

            SetText(
                "lblCity",
                lang,
                "City — optional",
                "Ville — optionnel",
                "Şehir — isteğe bağlı",
                "المدينة — اختياري");

            SetText(
                "lblCountry",
                lang,
                "Country — optional",
                "Pays — optionnel",
                "Ülke — isteğe bağlı",
                "الدولة — اختياري");

            SetText(
                "lblAuto14",
                lang,
                "Notes (optional)",
                "Notes (optionnel)",
                "Notlar (isteğe bağlı)",
                "ملاحظات (اختياري)");

            SetText(
                "lblAuto15",
                lang,
                "Fiscal year",
                "Exercice fiscal",
                "Mali yıl",
                "السنة المالية");

            SetText(
                "lblAuto16",
                lang,
                "Set the fiscal year start and end dates.",
                "Définissez le début et la fin de l'exercice.",
                "Mali yılın başlangıç ve bitiş tarihlerini belirleyin.",
                "حدّد بداية ونهاية السنة المالية.");

            SetText(
                "lblAuto17",
                lang,
                "From date *",
                "Date de début *",
                "Başlangıç *",
                "من تاريخ *");

            SetText(
                "lblAuto18",
                lang,
                "To date *",
                "Date de fin *",
                "Bitiş *",
                "إلى تاريخ *");

            SetText(
                "lblAuto19",
                lang,
                "Currency, calendar & language",
                "Devise, calendrier et langue",
                "Para birimi, takvim ve dil",
                "العملة والتقويم واللغة");

            SetText(
                "lblAuto20",
                lang,
                "Default currency *",
                "Devise par défaut *",
                "Varsayılan para birimi *",
                "العملة الافتراضية *");

            SetText(
                "lblAuto21",
                lang,
                "Decimal places",
                "Décimales",
                "Ondalık basamak",
                "عدد المنازل بعد الفاصلة");

            SetText(
                "lblAuto22",
                lang,
                "Calendar type",
                "Type de calendrier",
                "Takvim türü",
                "نوع التاريخ");

            SetText(
                "lblAuto23",
                lang,
                "Number grouping",
                "Groupement des nombres",
                "Sayı gruplama",
                "تقسيم الأرقام");

            SetText(
                "lblAuto24",
                lang,
                "Primary UI language",
                "Langue de l'interface",
                "Arayüz dili",
                "لغة الواجهة الأساسية");

            SetText(
                "lblAuto25",
                lang,
                "First system administrator",
                "Premier administrateur",
                "İlk sistem yöneticisi",
                "مدير النظام الأول");

            SetText(
                "lblAuto26",
                lang,
                "Create the first administrator account for this company.",
                "Créez le premier compte administrateur de cette société.",
                "Bu şirket için ilk yönetici hesabını oluşturun.",
                "أنشئ حساب المدير الأول للشركة.");

            SetText(
                "lblAuto27",
                lang,
                "Username *",
                "Nom d'utilisateur *",
                "Kullanıcı adı *",
                "اسم المستخدم *");

            SetText(
                "lblAuto28",
                lang,
                "Full name — optional",
                "Nom complet — optionnel",
                "Ad soyad — isteğe bağlı",
                "الاسم الكامل — اختياري");

            SetText(
                "lblAuto29",
                lang,
                "Password *",
                "Mot de passe *",
                "Şifre *",
                "كلمة المرور *");

            SetText(
                "lblAuto30",
                lang,
                "Confirm password *",
                "Confirmer le mot de passe *",
                "Şifreyi onayla *",
                "تأكيد كلمة المرور *");

            SetText(
                "lblAuto31",
                lang,
                "Storage & backup",
                "Stockage et sauvegarde",
                "Depolama ve yedekleme",
                "التخزين والنسخ الاحتياطي");

            SetText(
                "lblAuto32",
                lang,
                "Database path (managed) *",
                "Chemin de la base (géré) *",
                "Veritabanı yolu (yönetilen) *",
                "مسار قاعدة البيانات *");

            SetText(
                "lblAuto33",
                lang,
                "Alternate path — optional",
                "Chemin alternatif — optionnel",
                "Alternatif yol — isteğe bağlı",
                "مسار بديل — اختياري");

            SetText(
                "lblAuto34",
                lang,
                "Backup path (managed) *",
                "Chemin de sauvegarde (géré) *",
                "Yedekleme yolu (yönetilen) *",
                "مسار النسخ الاحتياطي *");

            SetText(
                "lblAuto35",
                lang,
                "Additional backup — optional",
                "Sauvegarde additionnelle — optionnel",
                "Ek yedek — isteğe bağlı",
                "نسخ احتياطي إضافي — اختياري");

            SetText(
                "lblAuto36",
                lang,
                "Frequency",
                "Fréquence",
                "Sıklık",
                "التكرار");

            SetText(
                "lblAuto37",
                lang,
                "Backup time",
                "Heure de sauvegarde",
                "Yedekleme saati",
                "توقيت النسخ");

            try
            {
                if (chkAutoBackup != null)
                {
                    chkAutoBackup.Content = lang switch
                    {
                        "en" => "Enable automatic backup",
                        "fr" => "Activer la sauvegarde automatique",
                        "tr" => "Otomatik yedeklemeyi etkinleştir",
                        _ => "تفعيل النسخ الاحتياطي الآلي"
                    };
                }
            }
            catch
            {
            }

            UpdateStepTitle(lang);
        }

        private void UpdateStepTitle(string lang)
        {
            var stepTitle =
                GetStepTitle(_currentStep, lang);

            txtStepTitle.Text = lang switch
            {
                "tr" =>
                    $"Adım {_currentStep} / {MaxStep} — {stepTitle}",

                "fr" =>
                    $"Étape {_currentStep} sur {MaxStep} — {stepTitle}",

                "en" =>
                    $"Step {_currentStep} of {MaxStep} — {stepTitle}",

                _ =>
                    $"الخطوة {_currentStep} من {MaxStep} — {stepTitle}"
            };
        }

        private void SetText(
            string controlName,
            string lang,
            string en,
            string fr,
            string tr,
            string ar)
        {
            try
            {
                if (FindName(controlName)
                    is not TextBlock textBlock)
                {
                    return;
                }

                textBlock.Text = lang switch
                {
                    "en" => en,
                    "fr" => fr,
                    "tr" => tr,
                    _ => ar
                };
            }
            catch
            {
            }
        }

        #endregion

        #region Navigation

        private void UpdateStepUi()
        {
            var lang = ResolveWizardLanguage();

            UpdateStepTitle(lang);

            btnBack.IsEnabled =
                _currentStep > MinStep &&
                !_isSaving;

            btnNext.Visibility =
                _currentStep < MaxStep
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            btnFinish.Visibility =
                _currentStep == MaxStep
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            btnNext.IsEnabled = !_isSaving;
            btnFinish.IsEnabled = !_isSaving;

            Page1.Visibility =
                _currentStep == 1
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            Page2.Visibility =
                _currentStep == 2
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            PageFiscal.Visibility =
                _currentStep == 3
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            PageCurrency.Visibility =
                _currentStep == 4
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            PageAdmin.Visibility =
                _currentStep == 5
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            PageStorage.Visibility =
                _currentStep == 6
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            if (_currentStep != 5)
            {
                ClearAdminPasswordAvailabilityError();
            }
        }

        private void UpdateFiscalHint()
        {
            if (dpFiscalStart.SelectedDate
                    is not DateTime start ||
                dpFiscalEnd.SelectedDate
                    is not DateTime end)
            {
                txtFiscalHint.Text = string.Empty;
                return;
            }

            var totalDays =
                (end.Date - start.Date).TotalDays + 1;

            var lang = ResolveWizardLanguage();

            if (totalDays > 0)
            {
                txtFiscalHint.Text = lang switch
                {
                    "en" =>
                        $"Fiscal year length: {totalDays:N0} days",

                    "fr" =>
                        $"Durée de l'exercice : {totalDays:N0} jours",

                    "tr" =>
                        $"Mali yıl süresi: {totalDays:N0} gün",

                    _ =>
                        $"إجمالي فترة السنة المالية: {totalDays:N0} يوماً"
                };
            }
            else
            {
                txtFiscalHint.Text = lang switch
                {
                    "en" =>
                        "Warning: end date must be after start date.",

                    "fr" =>
                        "Attention : la date de fin doit être " +
                        "postérieure à la date de début.",

                    "tr" =>
                        "Uyarı: bitiş tarihi başlangıçtan sonra " +
                        "olmalıdır.",

                    _ =>
                        "⚠️ خطأ: تاريخ النهاية يجب أن يكون بعد " +
                        "تاريخ البداية."
                };
            }
        }

        private void StopAutoProgressOnUserAction()
        {
            if (_isUserInteracted)
            {
                return;
            }

            _isUserInteracted = true;

            if (_autoProgressTimer.IsEnabled)
            {
                _autoProgressTimer.Stop();
            }
        }

        #endregion

        #region Event Handlers

        private void AutoProgressTimer_Tick(
            object? sender,
            EventArgs e)
        {
            if (_mode != StpWizMode.FirstRun ||
                _isSaving ||
                _isUserInteracted)
            {
                return;
            }

            if (_currentStep >= MaxStep)
            {
                _autoProgressTimer.Stop();
                return;
            }

            _currentStep++;
            UpdateStepUi();
        }

        private void BtnBack_Click(
            object sender,
            RoutedEventArgs e)
        {
            StopAutoProgressOnUserAction();

            if (_currentStep > MinStep)
            {
                _currentStep--;
                UpdateStepUi();
            }
        }

        private void BtnCancel_Click(
            object sender,
            RoutedEventArgs e)
        {
            StopAutoProgressOnUserAction();

            if (_isSaving)
            {
                return;
            }

            // Close through the normal closing pipeline.
            // FirstRun keeps its exit confirmation.
            Close();
        }

        private void StpWiz_PreviewKeyDown(
            object sender,
            KeyEventArgs e)
        {
            StopAutoProgressOnUserAction();

            if (e.Key == Key.Escape && !_isSaving)
            {
                e.Handled = true;
                Close();
            }
        }

        private async void BtnNext_Click(
            object sender,
            RoutedEventArgs e)
        {
            StopAutoProgressOnUserAction();

            if (!ValidateStep(_currentStep))
            {
                return;
            }

            if (_currentStep == 5 &&
                !await ValidateAdminPasswordAvailabilityAsync())
            {
                txtAdminPassword.Focus();
                return;
            }

            if (_currentStep < MaxStep)
            {
                _currentStep++;

                if (_currentStep == 6 &&
                    _mode == StpWizMode.NewCompany)
                {
                    await PopulateManagedStoragePathsAsync();
                }

                UpdateStepUi();
            }
        }

        private async void BtnFinish_Click(
            object sender,
            RoutedEventArgs e)
        {
            StopAutoProgressOnUserAction();
            await FinishWizardAsync();
        }

        protected override void OnClosing(
            CancelEventArgs e)
        {
            if (_isSaving)
            {
                e.Cancel = true;

                MessageBox.Show(
                    Msg(
                        "جاري حفظ بيانات الشركة، الرجاء الانتظار لحظة.",
                        "Saving company data, please wait a moment.",
                        "Enregistrement des données de la société, " +
                        "veuillez patienter.",
                        "Şirket verileri kaydediliyor, lütfen bekleyin."),
                    "ShouTech ERP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            if (!CompletedSuccessfully &&
                _mode == StpWizMode.FirstRun)
            {
                var response = MessageBox.Show(
                    Msg(
                        "لم يتم إكمال المعالج بعد. هل تريد الخروج؟",
                        "The wizard is not complete yet. " +
                        "Do you want to exit?",
                        "L'assistant n'est pas encore terminé. " +
                        "Voulez-vous quitter ?",
                        "Sihirbaz henüz tamamlanmadı. " +
                        "Çıkmak istiyor musunuz?"),
                    Msg(
                        "تأكيد الخروج",
                        "Confirm exit",
                        "Confirmer la sortie",
                        "Çıkışı onayla"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (response == MessageBoxResult.No)
                {
                    e.Cancel = true;
                    return;
                }
            }

            _autoProgressTimer?.Stop();

            base.OnClosing(e);
        }

        #endregion

        #region Validation

        private bool ValidateStep(int stepIndex)
        {
            switch (stepIndex)
            {
                case 2:
                    // Only the local company name is required.
                    // Other company identity fields are optional.

                    if (string.IsNullOrWhiteSpace(
                        txtCompanyName.Text))
                    {
                        ShowSoftWarning(
                            Msg(
                                "يرجى إدخال اسم الشركة.",
                                "Please enter the company name.",
                                "Veuillez saisir le nom de la société.",
                                "Lütfen şirket adını girin."),
                            txtCompanyName);

                        return false;
                    }

                    if (!string.IsNullOrWhiteSpace(
                        txtEmail.Text) &&
                        !IsValidEmail(
                            txtEmail.Text.Trim()))
                    {
                        ShowSoftWarning(
                            Msg(
                                "صيغة البريد الإلكتروني غير صحيحة.",
                                "Invalid email format.",
                                "Format d'e-mail non valide.",
                                "E-posta biçimi geçersiz."),
                            txtEmail);

                        return false;
                    }

                    break;

                case 3:
                    if (dpFiscalStart.SelectedDate
                            is not DateTime start ||
                        dpFiscalEnd.SelectedDate
                            is not DateTime end)
                    {
                        ShowSoftWarning(
                            Msg(
                                "يرجى تحديد تاريخي بداية ونهاية السنة المالية.",
                                "Please select the fiscal year " +
                                "start and end dates.",
                                "Veuillez sélectionner les dates de " +
                                "début et de fin de l'exercice.",
                                "Lütfen mali yıl başlangıç ve bitiş " +
                                "tarihlerini seçin."));

                        return false;
                    }

                    if (end.Date <= start.Date)
                    {
                        ShowSoftWarning(
                            Msg(
                                "تاريخ النهاية يجب أن يكون بعد تاريخ البداية.",
                                "The end date must be after the " +
                                "start date.",
                                "La date de fin doit être postérieure " +
                                "à la date de début.",
                                "Bitiş tarihi başlangıç tarihinden " +
                                "sonra olmalıdır."));

                        return false;
                    }

                    break;

                case 4:
                    if (cmbCurrency.SelectedItem is not ArabCurr)
                    {
                        ShowSoftWarning(
                            Msg(
                                "يرجى اختيار العملة الافتراضية.",
                                "Please select the default currency.",
                                "Veuillez sélectionner la devise par défaut.",
                                "Lütfen varsayılan para birimini seçin."));

                        return false;
                    }

                    break;

                case 5:
                    if (string.IsNullOrWhiteSpace(
                        txtAdminUser.Text))
                    {
                        ShowSoftWarning(
                            Msg(
                                "يرجى إدخال اسم المستخدم.",
                                "Please enter the username.",
                                "Veuillez saisir le nom d'utilisateur.",
                                "Lütfen kullanıcı adını girin."),
                            txtAdminUser);

                        return false;
                    }

                    if (string.IsNullOrEmpty(
                        txtAdminPassword.Password))
                    {
                        ShowSoftWarning(
                            Msg(
                                "يرجى إدخال كلمة المرور.",
                                "Please enter the password.",
                                "Veuillez saisir le mot de passe.",
                                "Lütfen şifreyi girin."),
                            txtAdminPassword);

                        return false;
                    }

                    if (!string.Equals(
                        txtAdminPassword.Password,
                        txtAdminPasswordConfirm.Password,
                        StringComparison.Ordinal))
                    {
                        ShowSoftWarning(
                            Msg(
                                "كلمة المرور وتأكيدها غير متطابقين.",
                                "Password and confirmation do not match.",
                                "Le mot de passe et sa confirmation " +
                                "ne correspondent pas.",
                                "Şifre ve onayı eşleşmiyor."));

                        return false;
                    }

                    break;

                case 6:
                    // These paths are mandatory but fully managed by
                    // ShouTech. They are not user-editable fields.

                    if (string.IsNullOrWhiteSpace(
                        txtDbPath.Text) ||
                        !IsValidPath(
                            txtDbPath.Text.Trim()))
                    {
                        ShowSoftWarning(
                            Msg(
                                "تعذر تحديد مسار قاعدة البيانات الذي يديره ShouTech.",
                                "ShouTech could not determine the " +
                                "managed database path.",
                                "ShouTech n’a pas pu déterminer le " +
                                "chemin géré de la base de données.",
                                "ShouTech tarafından yönetilen " +
                                "veritabanı yolu belirlenemedi."),
                            txtDbPath);

                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(
                        txtBkpPath.Text) ||
                        !IsValidPath(
                            txtBkpPath.Text.Trim()))
                    {
                        ShowSoftWarning(
                            Msg(
                                "تعذر تحديد مسار النسخ الاحتياطي الذي يديره ShouTech.",
                                "ShouTech could not determine the " +
                                "managed backup path.",
                                "ShouTech n’a pas pu déterminer le " +
                                "chemin géré des sauvegardes.",
                                "ShouTech tarafından yönetilen " +
                                "yedekleme yolu belirlenemedi."),
                            txtBkpPath);

                        return false;
                    }

                    break;
            }

            return true;
        }

        private bool ValidateAllSteps()
        {
            for (
                var i = MinStep;
                i <= MaxStep;
                i++)
            {
                if (!ValidateStep(i))
                {
                    _currentStep = i;
                    UpdateStepUi();
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region Company Creation

        private async Task FinishWizardAsync()
        {
            if (_isSaving)
            {
                return;
            }

            if (!ValidateAllSteps())
            {
                return;
            }

            if (!await ValidateAdminPasswordAvailabilityAsync())
            {
                _currentStep = 5;
                UpdateStepUi();
                txtAdminPassword.Focus();
                return;
            }

            try
            {
                SetBusyState(
                    true,
                    "Creating company...");

                var request = BuildRequest();

                AppHost.Logging.LogInfo(
                    "CompanyCreation",
                    $"Starting company creation: " +
                    $"{request.CompanyNameAr}");

                var result =
                    await AppHost.CompanyCreation
                        .CreateAsync(request);

                if (result.Success)
                {
                    AppHost.Logging.LogInfo(
                        "CompanyCreation",
                        $"Company creation succeeded: " +
                        $"{result.CompanyCode}");

                    CompletedSuccessfully = true;
                    CreatedCompanyCode = result.CompanyCode;

                    MessageBox.Show(
                        Msg(
                            $"تم إنشاء الشركة والمستخدم بنجاح!\n\n" +
                            $"• الشركة: {result.CompanyNameAr}\n" +
                            $"• كود الشركة: {result.CompanyCode}\n" +
                            $"• حساب المدير: {request.AdminUsername}",

                            $"Company and administrator created " +
                            $"successfully!\n\n" +
                            $"• Company: {result.CompanyNameAr}\n" +
                            $"• Code: {result.CompanyCode}\n" +
                            $"• Admin: {request.AdminUsername}",

                            $"Société et administrateur créés " +
                            $"avec succès !\n\n" +
                            $"• Société : {result.CompanyNameAr}\n" +
                            $"• Code : {result.CompanyCode}\n" +
                            $"• Admin : {request.AdminUsername}",

                            $"Şirket ve yönetici başarıyla oluşturuldu!\n\n" +
                            $"• Şirket: {result.CompanyNameAr}\n" +
                            $"• Kod: {result.CompanyCode}\n" +
                            $"• Yönetici: {request.AdminUsername}"),
                        "ShouTech ERP",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);

                    CompleteWizard();
                }
                else
                {
                    AppHost.Logging.LogWarning(
                        "CompanyCreation",
                        $"Company creation failed: " +
                        $"{result.Message}");

                    MessageBox.Show(
                        Msg(
                            $"لم يتم إنشاء الشركة.\n\n" +
                            $"{result.Message}\n\n" +
                            "راجع البيانات أو إعدادات الاتصال " +
                            "ثم حاول مرة أخرى.",

                            $"Company was not created.\n\n" +
                            $"{result.Message}\n\n" +
                            "Review the data or connection settings " +
                            "and try again.",

                            $"La société n'a pas été créée.\n\n" +
                            $"{result.Message}\n\n" +
                            "Vérifiez les données ou les paramètres " +
                            "de connexion, puis réessayez.",

                            $"Şirket oluşturulamadı.\n\n" +
                            $"{result.Message}\n\n" +
                            "Verileri veya bağlantı ayarlarını " +
                            "kontrol edip tekrar deneyin."),
                        "ShouTech ERP",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                AppHost.Logging.LogError(
                    "CompanyCreation",
                    $"Unexpected error during company creation: " +
                    $"{ex.Message}",
                    ex);

                MessageBox.Show(
                    Msg(
                        "تعذر إنشاء الشركة بسبب خطأ غير متوقع. " +
                        "تم تسجيل التفاصيل للمراجعة.",

                        "Company could not be created due to an " +
                        "unexpected error. Details were logged for review.",

                        "Impossible de créer la société en raison " +
                        "d'une erreur inattendue. Les détails ont été enregistrés.",

                        "Beklenmeyen bir hata nedeniyle şirket " +
                        "oluşturulamadı. Ayrıntılar incelenmek üzere kaydedildi."),
                    "ShouTech ERP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                SetBusyState(false);
            }
        }

        /// <summary>
        /// Completes the wizard and opens the company selection window.
        /// </summary>
        private void CompleteWizard()
        {
            if (_mode == StpWizMode.NewCompany)
            {
                Close();
                return;
            }

            var companyWindow = new ComWin();

            System.Windows.Application.Current.MainWindow =
                companyWindow;

            companyWindow.Show();

            Close();
        }

        private NewCoReq BuildRequest()
        {
            var currency =
                cmbCurrency.SelectedItem as ArabCurr ??
                ArabCurr.All[0];

            var decimalPlaces =
                int.TryParse(
                    (cmbDecimalPlaces.SelectedItem
                        as ComboBoxItem)?
                        .Content?
                        .ToString(),
                    out var dp)
                    ? dp
                    : 2;

            var langCode =
                (cmbLanguageCode.SelectedItem
                    as ComboBoxItem)?
                    .Tag?
                    .ToString()
                ?? "ar";

            var coaCode =
                (cmbCoaTemplate?.SelectedItem
                    as CoaTemplateItem)?
                    .Code
                ?? cmbCoaTemplate?.SelectedValue?.ToString()
                ?? "SIMPLE";

            var warehouseName =
                string.IsNullOrWhiteSpace(
                    txtDefaultWarehouse?.Text)
                    ? "Main Warehouse"
                    : txtDefaultWarehouse.Text.Trim();

            return new NewCoReq
            {
                CompanyNameAr =
                    txtCompanyName.Text.Trim(),

                CompanyNameEn =
                    txtCompanyNameEn.Text.Trim(),

                TaxNumber =
                    txtTaxNumber.Text.Trim(),

                License =
                    txtLicense.Text.Trim(),

                Email =
                    txtEmail.Text.Trim(),

                Website =
                    txtWebsite.Text.Trim(),

                Phone =
                    txtPhone.Text.Trim(),

                Mobile =
                    txtMobile.Text.Trim(),

                AddressLine1 =
                    txtAddressLine1.Text.Trim(),

                AddressLine2 =
                    txtAddressLine2.Text.Trim(),

                City =
                    txtCity.Text.Trim(),

                Country =
                    txtCountry.Text.Trim(),

                Notes =
                    txtNotes.Text.Trim(),

                FiscalYearStart =
                    dpFiscalStart.SelectedDate ??
                    new DateTime(
                        DateTime.Today.Year,
                        1,
                        1),

                FiscalYearEnd =
                    dpFiscalEnd.SelectedDate ??
                    new DateTime(
                        DateTime.Today.Year,
                        12,
                        31),

                CurrencyCode =
                    currency.Code,

                DecimalPlaces =
                    decimalPlaces,

                CalendarType =
                    (cmbCalendarType.SelectedItem
                        as ComboBoxItem)?
                        .Content?
                        .ToString()
                    ?? "Gregorian",

                NumberGrouping =
                    (cmbNumberGrouping.SelectedItem
                        as ComboBoxItem)?
                        .Content?
                        .ToString()
                    ?? "3-3-3",

                LanguageCode =
                    langCode,

                CoaTemplateCode =
                    coaCode,

                DefaultWarehouseName =
                    warehouseName,

                AdminUsername =
                    txtAdminUser.Text.Trim(),

                AdminPassword =
                    txtAdminPassword.Password,

                AdminFullName =
                    string.IsNullOrWhiteSpace(
                        txtAdminFullName.Text)
                        ? txtAdminUser.Text.Trim()
                        : txtAdminFullName.Text.Trim(),

                DbPath =
                    txtDbPath.Text.Trim(),

                AltDbPath =
                    txtAltDbPath.Text.Trim(),

                BackupPath =
                    txtBkpPath.Text.Trim(),

                AltBackupPath =
                    txtAltBkpPath.Text.Trim(),

                AutoBackup =
                    chkAutoBackup.IsChecked == true,

                BackupSchedule =
                    (cmbBackupSchedule.SelectedItem
                        as ComboBoxItem)?
                        .Content?
                        .ToString()
                    ?? "Daily",

                BackupTime =
                    txtBackupTime.Text.Trim()
            };
        }

        #endregion

        #region Storage

        private async Task PopulateManagedStoragePathsAsync()
        {
            if (_mode != StpWizMode.NewCompany)
            {
                return;
            }

            try
            {
                var companies =
                    await CoLocalStore
                        .LoadAllAsync()
                        .ConfigureAwait(true);

                var nextNumber =
                    companies
                        .Select(c =>
                            int.TryParse(
                                c.Code,
                                out var n)
                                ? n
                                : 0)
                        .DefaultIfEmpty(0)
                        .Max() + 1;

                var code =
                    nextNumber.ToString(
                        "000",
                        System.Globalization.CultureInfo.InvariantCulture);

                var databaseDirectory =
                    AppPaths.Database;

                var backupDirectory =
                    AppPaths.CompanyBackup(
                        $"ShouTech{code}");

                Directory.CreateDirectory(
                    databaseDirectory);

                Directory.CreateDirectory(
                    backupDirectory);

                txtDbPath.Text =
                    Path.Combine(
                        databaseDirectory,
                        $"ShouTech{code}.db");

                txtBkpPath.Text =
                    backupDirectory;
            }
            catch (Exception ex)
            {
                AppHost.Logging.LogWarning(
                    "CompanyWizard",
                    $"Unable to generate managed storage paths: " +
                    $"{ex.Message}");
            }
        }

        #endregion

        #region Busy State

        private void SetBusyState(
            bool isBusy,
            string statusMessage = "")
        {
            _isSaving = isBusy;

            Mouse.OverrideCursor =
                isBusy
                    ? Cursors.Wait
                    : null;

            btnFinish.Content =
                isBusy
                    ? statusMessage
                    : ResolveWizardLanguage() switch
                    {
                        "en" => "Finish",
                        "fr" => "Terminer",
                        "tr" => "Bitir",
                        _ => "إنهاء"
                    };

            UpdateStepUi();
        }

        #endregion

        #region Password Validation

        private void ClearPasswordFields()
        {
            txtAdminPassword.Password = string.Empty;
            txtAdminPasswordConfirm.Password = string.Empty;

            ClearAdminPasswordAvailabilityError();
        }

        private async void TxtAdminUser_TextChanged(
            object sender,
            TextChangedEventArgs e)
        {
            if (_currentStep != 5)
            {
                return;
            }

            await ValidateAdminPasswordAvailabilityAsync();
        }

        private async void TxtAdminPassword_PasswordChanged(
            object sender,
            RoutedEventArgs e)
        {
            if (_currentStep != 5)
            {
                return;
            }

            await ValidateAdminPasswordAvailabilityAsync();
        }

        private async Task<bool>
            ValidateAdminPasswordAvailabilityAsync()
        {
            if (_isCheckingPasswordAvailability)
            {
                return string.IsNullOrWhiteSpace(
                    txtAdminPasswordAvailabilityError.Text);
            }

            var username =
                txtAdminUser.Text.Trim();

            var password =
                txtAdminPassword.Password;

            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrEmpty(password))
            {
                ClearAdminPasswordAvailabilityError();
                return true;
            }

            _isCheckingPasswordAvailability = true;

            try
            {
                var owner =
                    await CoLocalStore
                        .FindPasswordOwnerAsync(password);

                if (owner == null ||
                    string.Equals(
                        owner.AdminUsername,
                        username,
                        StringComparison.OrdinalIgnoreCase))
                {
                    ClearAdminPasswordAvailabilityError();
                    return true;
                }

                txtAdminPasswordAvailabilityError.Text =
                    Msg(
                        $"كلمة المرور غير متاحة. " +
                        $"هي مستخدمة من المستخدم «{owner.AdminUsername}».",

                        $"Password is not available. " +
                        $"It is already used by user " +
                        $"«{owner.AdminUsername}».",

                        $"Mot de passe indisponible. " +
                        $"Déjà utilisé par «{owner.AdminUsername}».",

                        $"Şifre kullanılamıyor. " +
                        $"«{owner.AdminUsername}» kullanıcısı tarafından kullanılıyor.");

                txtAdminPasswordAvailabilityError.Visibility =
                    Visibility.Visible;

                return false;
            }
            finally
            {
                _isCheckingPasswordAvailability = false;
            }
        }

        private void ClearAdminPasswordAvailabilityError()
        {
            txtAdminPasswordAvailabilityError.Text =
                string.Empty;

            txtAdminPasswordAvailabilityError.Visibility =
                Visibility.Collapsed;
        }

        #endregion

        #region General Helpers

        /// <summary>
        /// Shows a non-threatening validation message and focuses
        /// the related control when provided.
        /// </summary>
        private static void ShowSoftWarning(
            string message,
            Control? controlToFocus = null)
        {
            MessageBox.Show(
                message,
                "ShouTech ERP",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            controlToFocus?.Focus();
        }

        private static bool IsValidEmail(
            string email)
        {
            return Regex.IsMatch(
                email,
                @"^[^@\s]+@[^@\s]+\.[^@\s]+$",
                RegexOptions.IgnoreCase);
        }

        private static bool IsValidPath(
            string path)
        {
            try
            {
                var fullPath =
                    Path.GetFullPath(path);

                return Path.IsPathRooted(fullPath);
            }
            catch
            {
                return false;
            }
        }

        #endregion
    }
}
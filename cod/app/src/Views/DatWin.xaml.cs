using Microsoft.Win32;
using Npgsql;
using System.Globalization;
using System.IO;
using System.Text;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ShouTech.App.Services;

namespace ShouTech.App.Views;

/// <summary>
/// Compact ShouTech data exchange window.
/// The UI deliberately does not claim a successful import/export until the data engine completes it.
/// </summary>
public partial class DatWin : Window
{
    private enum ExchangeMode { Import, Export }
    private ExchangeMode _mode = ExchangeMode.Import;
    private string _lastDetails = string.Empty;

    public DatWin() : this(ExchangeMode.Import)
    {
    }

    public DatWin(bool exportMode) : this(exportMode ? ExchangeMode.Export : ExchangeMode.Import)
    {
    }

    private DatWin(ExchangeMode mode)
    {
        _mode = mode;
        InitializeComponent();
        Loaded += (_, _) =>
        {
            RefreshTexts();
            ApplyMode();
            RefreshMetadata();
        };
        AppServiceHost.Localization.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) => AppServiceHost.Localization.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshTexts();
        ApplyMode();
        RefreshMetadata();
    }

    private static string L(string key, string fallback)
        => AppServiceHost.Localization.GetString($"DataExchange.{key}", fallback);

    private void RefreshTexts()
    {
        Title = L("Title", "Data Import &amp; Export");
        TitleText.Text = L("Title", "Data Import &amp; Export");
        ImportTab.Header = L("Import", "Import Data");
        ExportTab.Header = L("Export", "Export Data");
        StartButton.Content = L("Start", "Start");
        ResultTitleText.Text = L("Result", "Operation result");
        DetailsButton.Content = L("Details", "View details");
        CloseButton.Content = L("Close", "Close");
        ImportBrowseButton.ToolTip = L("Browse", "Choose file");
        ExportBrowseButton.ToolTip = L("Browse", "Choose destination");
        ImportPasswordLabel.Text = L("Password", "Package password");
        ExportPasswordLabel.Text = L("Password", "Package password");
        ExportPasswordConfirmLabel.Text = L("ConfirmPassword", "Confirm password");
    }

    private void ApplyMode()
    {
        ModeTabs.SelectedItem = _mode == ExchangeMode.Import ? ImportTab : ExportTab;
        PathHintText.Text = _mode == ExchangeMode.Import
            ? L("ReadyImport", "Choose a .stei file, then start the operation.")
            : L("ReadyExport", "Choose where to save the .stei file, then start the operation.");

        ResultStatusText.Text = L("Ready", "Ready");
        ResultTextBox.Text = string.Empty;
        OperationProgress.Visibility = Visibility.Collapsed;
        DetailsButton.IsEnabled = false;
    }

    private void ModeTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized || e.Source != ModeTabs)
            return;

        _mode = ModeTabs.SelectedItem == ExportTab ? ExchangeMode.Export : ExchangeMode.Import;
        ApplyMode();
    }

    private void ImportBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = L("Import", "Import Data"),
            Filter = L("OpenPackage", "ShouTech Export/Import (*.stei)|*.stei"),
            CheckFileExists = true,
            Multiselect = false,
            AddExtension = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        if (!string.Equals(Path.GetExtension(dialog.FileName), ".stei", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(L("InvalidExtension", "The import file must use the .stei extension."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ImportPathBox.Text = dialog.FileName;
        ResultStatusText.Text = L("Ready", "Ready");
        ResultTextBox.Text = string.Empty;
        DetailsButton.IsEnabled = false;
    }

    private void ExportBrowse_Click(object sender, RoutedEventArgs e)
    {
        var now = DateTime.Now;
        var company = GetCurrentCompanyCode();
        var fileName = $"ShouTech_{SanitizeFilePart(company)}_{now:yyyyMMdd_HHmmss}.stei";

        var dialog = new SaveFileDialog
        {
            Title = L("Export", "Export Data"),
            Filter = L("SavePackage", "ShouTech Export/Import (*.stei)|*.stei"),
            DefaultExt = ".stei",
            AddExtension = true,
            FileName = fileName,
            OverwritePrompt = true,
            ValidateNames = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        ExportPathBox.Text = dialog.FileName;
        ResultStatusText.Text = L("Ready", "Ready");
        ResultTextBox.Text = string.Empty;
        DetailsButton.IsEnabled = false;
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        StartButton.IsEnabled = false;
        DetailsButton.IsEnabled = false;
        OperationProgress.Visibility = Visibility.Visible;
        OperationProgress.IsIndeterminate = false;
        OperationProgress.Value = 0;
        ResultStatusText.Text = L("Running", "Operation in progress...");
        ResultTextBox.Text = string.Empty;

        try
        {
            if (_mode == ExchangeMode.Import)
            {
                var path = ImportPathBox.Text.Trim();
                var password = ImportPasswordBox.Password;
                if (string.IsNullOrWhiteSpace(path))
                {
                    MessageBox.Show(L("NoFile", "Select an import file first."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (string.IsNullOrWhiteSpace(password))
                {
                    MessageBox.Show(L("NoPassword", "Enter the package password."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var progress = new Progress<(long done, long total)>(p => OperationProgress.Value = p.total <= 0 ? 0 : Math.Min(100, p.done * 100d / p.total));
                var result = await SteiSvc.ImportAsync(path, password, simulation: false, progress: progress, ct: CancellationToken.None);
                ShowResult(result, path, false);
            }
            else
            {
                var path = ExportPathBox.Text.Trim();
                var password = ExportPasswordBox.Password;
                var confirm = ExportPasswordConfirmBox.Password;
                if (string.IsNullOrWhiteSpace(path))
                {
                    MessageBox.Show(L("NoDestination", "Select an export destination first."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                {
                    MessageBox.Show(L("WeakPassword", "Use a package password of at least 8 characters."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!string.Equals(password, confirm, StringComparison.Ordinal))
                {
                    MessageBox.Show(L("PasswordMismatch", "The package passwords do not match."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var progress = new Progress<(long done, long total)>(p => OperationProgress.Value = p.total <= 0 ? 0 : Math.Min(100, p.done * 100d / p.total));
                var result = await SteiSvc.ExportAsync(path, password, progress: progress, ct: CancellationToken.None);
                ShowResult(result, path, true);
            }
        }
        catch (OperationCanceledException)
        {
            ResultStatusText.Text = L("Cancelled", "Operation cancelled");
        }
        catch (Exception ex)
        {
            ResultStatusText.Text = L("Failed", "Operation failed");
            ResultTextBox.Text = BuildFailureText(ex);
            _lastDetails = ResultTextBox.Text;
            DetailsButton.IsEnabled = true;
        }
        finally
        {
            OperationProgress.Visibility = Visibility.Collapsed;
            ImportPasswordBox.Clear();
            ExportPasswordBox.Clear();
            ExportPasswordConfirmBox.Clear();
            StartButton.IsEnabled = true;
        }
    }

    private void ShowResult(SteiResult result, string path, bool export)
    {
        ResultStatusText.Text = result.Success
            ? L("Success", "Completed successfully")
            : result.Partial
                ? L("Partial", "Completed with issues")
                : L("Failed", "Operation failed");

        var lines = new List<string>
        {
            export ? L("ExportResult", "Export result") : L("ImportResult", "Import result"),
            new string('─', 42),
            $"{L("Message", "Message")}: {result.Message}",
            $"{L("Rows", "Rows")}: {result.Rows.ToString("N0", CultureInfo.InvariantCulture)}",
            $"{L("FailedRows", "Failed rows")}: {result.FailedRows.ToString("N0", CultureInfo.InvariantCulture)}",
            $"{L("Tables", "Tables")}: {result.Tables.ToString(CultureInfo.InvariantCulture)}",
            $"{L("FailedTables", "Failed tables")}: {result.FailedTables.ToString(CultureInfo.InvariantCulture)}",
            $"{L("Date", "Date")}: {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            $"{L("Time", "Time")}: {DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}",
            $"{L("User", "User")}: {GetCurrentUserName()}",
            $"{L("Company", "Company")}: {GetCurrentCompanyCode()}",
            $"{L("Database", "Database")}: {GetCurrentDatabaseName()}",
            $"{L("Provider", "Provider")}: {GetCurrentProvider()}",
            $"{(export ? L("OutputFile", "Output file") : L("InputFile", "Input file"))}: {path}"
        };
        if (result.Errors.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add(L("Errors", "Details"));
            lines.AddRange(result.Errors.Take(20).Select((x, i) => $"{i + 1}. {x}"));
            if (result.Errors.Count > 20) lines.Add($"... +{result.Errors.Count - 20} {L("More", "more")}");
        }
        ResultTextBox.Text = string.Join(Environment.NewLine, lines);
        _lastDetails = ResultTextBox.Text;
        DetailsButton.IsEnabled = result.Errors.Count > 0;
    }

    private static string BuildFailureText(Exception ex)
        => string.Join(Environment.NewLine,
            L("Failed", "Operation failed"),
            new string('─', 42),
            $"{L("Date", "Date")}: {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            $"{L("Time", "Time")}: {DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}",
            $"{L("User", "User")}: {GetCurrentUserName()}",
            $"{L("Company", "Company")}: {GetCurrentCompanyCode()}",
            $"{L("Database", "Database")}: {GetCurrentDatabaseName()}",
            $"{L("Provider", "Provider")}: {GetCurrentProvider()}",
            $"{L("Error", "Error")}: {ex.Message}");

    private void DetailsButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastDetails))
            return;

        MessageBox.Show(_lastDetails, L("Details", "Details"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RefreshMetadata()
    {
        MetadataText.Text = string.Join("  •  ",
            $"{L("User", "User")}: {GetCurrentUserName()}",
            $"{L("Company", "Company")}: {GetCurrentCompanyCode()}",
            $"{L("Database", "Database")}: {GetCurrentDatabaseName()}",
            $"{L("Provider", "Provider")}: {GetCurrentProvider()}");
    }

    private static string GetCurrentUserName()
    {
        try
        {
            var user = AppState.CurrentUser;
            if (user is not null)
                return !string.IsNullOrWhiteSpace(user.FullName) ? user.FullName : user.Username;
        }
        catch { }
        return Environment.UserName;
    }

    private static string GetCurrentCompanyCode()
        => string.IsNullOrWhiteSpace(AppState.CurrentCompanyCode) ? "-" : AppState.CurrentCompanyCode!;

    private static string GetCurrentDatabaseName()
    {
        try
        {
            var connection = DatabaseRuntime.GetConnectionString();
            if (DatabaseRuntime.IsSqlite())
            {
                var source = DatabaseRuntime.GetSqliteDataSource(connection);
                if (!string.IsNullOrWhiteSpace(source) && !source.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                    return Path.GetFileName(source);
            }
            else if (DatabaseRuntime.IsPostgreSql() && !string.IsNullOrWhiteSpace(connection))
            {
                var builder = new NpgsqlConnectionStringBuilder(connection);
                if (!string.IsNullOrWhiteSpace(builder.Database))
                    return builder.Database;
            }
        }
        catch { }

        return "-";
    }

    private static string GetCurrentProvider()
        => DatabaseRuntime.GetProvider();

    private static string SanitizeFilePart(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Company";

        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
            builder.Append(invalid.Contains(ch) ? '_' : ch);

        return builder.ToString();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}

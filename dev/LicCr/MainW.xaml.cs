using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace LicenseCreator;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        UpdatePackageMode();
    }

    private void PackageChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        => UpdatePackageMode();

    private void UpdatePackageMode()
    {
        if (PackageBox is null || ModulesBox is null)
            return;

        var package = (PackageBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString();
        ModulesBox.IsEnabled = string.Equals(package, "Custom modules", StringComparison.OrdinalIgnoreCase);
    }

    private void BrowseKey(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PEM key files (*.pem)|*.pem|All files (*.*)|*.*" };
        if (dialog.ShowDialog() == true)
            KeyBox.Text = dialog.FileName;
    }

    private void BrowseRequest(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Activation requests (*.streq)|*.streq|All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var preview = ReadRequestPreview(dialog.FileName);
            RequestBox.Text = dialog.FileName;
            ModulesBox.Text = string.Join(",", preview.Modules);
            if (!string.IsNullOrWhiteSpace(preview.Company))
                CompanyBox.Text = preview.Company;
            else
                CompanyBox.Clear();
            StatusBox.Text = "Request preview loaded. The request signature and module scope are verified again before issuance.";
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
        {
            RequestBox.Text = string.Empty;
            StatusBox.Text = $"Request preview failed. Nothing issued. {ex.Message}";
        }
    }

    private static (List<string> Modules, string? Company) ReadRequestPreview(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > 1_048_576)
            throw new InvalidOperationException("The activation request file is missing or exceeds the 1 MB preview limit.");

        using var document = JsonDocument.Parse(
            File.ReadAllText(path),
            new JsonDocumentOptions { MaxDepth = 32 });
        JsonDocument? payloadDocument = null;
        try
        {
            var payload = document.RootElement;
            if (payload.TryGetProperty("payload", out var payloadElement) &&
                payloadElement.ValueKind == JsonValueKind.String)
            {
                var payloadJson = payloadElement.GetString();
                if (string.IsNullOrWhiteSpace(payloadJson))
                    throw new InvalidOperationException("The activation request payload is empty.");
                payloadDocument = JsonDocument.Parse(
                    payloadJson,
                    new JsonDocumentOptions { MaxDepth = 32 });
                payload = payloadDocument.RootElement;
            }

            if (!TryFindStringArray(payload, "RequestedModules", out var modules) || modules.Count == 0)
                throw new InvalidOperationException("The request does not contain a module selection.");

            var company = FindString(payload, "CompanyName");
            if (string.IsNullOrWhiteSpace(company))
                company = FindString(payload, "CompanyCode");
            return (modules, company);
        }
        finally
        {
            payloadDocument?.Dispose();
        }
    }

    private static bool TryFindStringArray(JsonElement element, string propertyName, out List<string> values)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.Array)
                {
                    values = property.Value.EnumerateArray()
                        .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null)
                        .Where(value => !string.IsNullOrWhiteSpace(value))
                        .Select(value => value!.Trim())
                        .ToList();
                    return values.Count > 0;
                }

                if (TryFindStringArray(property.Value, propertyName, out values))
                    return true;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (TryFindStringArray(item, propertyName, out values))
                    return true;
            }
        }

        values = new List<string>();
        return false;
    }

    private static string? FindString(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String)
                    return property.Value.GetString();

                var nested = FindString(property.Value, propertyName);
                if (!string.IsNullOrWhiteSpace(nested))
                    return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindString(item, propertyName);
                if (!string.IsNullOrWhiteSpace(nested))
                    return nested;
            }
        }

        return null;
    }

    private void BrowseOutput(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "License files (*.dat)|*.dat|All files (*.*)|*.*", FileName = "license.dat" };
        if (dialog.ShowDialog() == true)
            OutputBox.Text = dialog.FileName;
    }

    private string RunCli(string[] args)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        Console.SetOut(writer);
        Console.SetError(writer);
        try
        {
            Cli.Run(args);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
        return writer.ToString().Trim();
    }

    private void CreateLicense(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Text.Trim();
        var company = CompanyBox.Text.Trim();
        var output = OutputBox.Text.Trim();
        var requestPath = RequestBox.Text.Trim();
        if (key.Length == 0 || output.Length == 0 || (company.Length == 0 && requestPath.Length == 0))
        {
            StatusBox.Text = "ERROR: key file, company or a verified activation request, and output file are required. Nothing issued.";
            return;
        }

        var bindingMode = (BindingBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "Dongle";
        if (bindingMode.Equals("Dongle", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(DongleBox.Text))
        {
            StatusBox.Text = "Enter the serial number printed on the customer's dongle. Nothing issued.";
            return;
        }
        if (bindingMode.Equals("Hardware", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(RequestBox.Text))
        {
            StatusBox.Text = "Hardware binding requires a signed customer activation request containing the device fingerprint. Nothing issued.";
            return;
        }

        var expires = (ExpiresPicker.SelectedDate ?? new DateTime(2027, 12, 31))
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var args = new List<string>
        {
            "issue", "--key", key,
            "--max-users", UsersBox.Text.Trim(),
            "--max-companies", CompaniesBox.Text.Trim(),
            "--expires", expires, "--out", output, "--force",
            "--binding-mode", (BindingBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "Dongle"
        };
        if (company.Length > 0)
        {
            args.Add("--company");
            args.Add(company);
        }

        var selectedPackage = (PackageBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString();
        if (!string.IsNullOrWhiteSpace(selectedPackage) &&
            !string.Equals(selectedPackage, "Custom modules", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--package");
            args.Add(selectedPackage);
        }
        else
        {
            args.Add("--modules");
            args.Add(ModulesBox.Text.Trim());
        }

        if (string.Equals((BindingBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString(), "Dongle", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--dongle-serial");
            args.Add(DongleBox.Text.Trim());
        }
        if (RequestBox.Text.Trim().Length > 0)
        {
            args.Add("--request");
            args.Add(RequestBox.Text.Trim());
        }
        else
        {
            args.Add("--device-info");
            args.Add(DeviceBox.Text.Trim());
        }
        StatusBox.Text = RunCli(args.ToArray());
    }

    private void VerifyLicense(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Text.Trim();
        var publicKey = key.Replace("-private.pem", "-public.pem", StringComparison.OrdinalIgnoreCase);
        StatusBox.Text = RunCli(new[] { "verify", "--pub", publicKey, "--file", OutputBox.Text.Trim() });
    }
}

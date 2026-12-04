using System;
using System.Windows;
using ShouTech.App.Localization;
using ShouTech.App.Services;
using ShouTech.Domain;

namespace ShouTech.App.Views;

/// <summary>
/// Standalone account card window. The card body lives in
/// <see cref="AccCardPanel"/>, shared with the chart-of-accounts
/// window (one-window chart + card, docs/COA_ONE_WINDOW_STUDY.md);
/// this window adds record navigation and its action buttons for
/// callers that open a single account card directly.
/// </summary>
public partial class AccCard : BaseWin, IInfoContextProvider
{
    protected override string? ScheduleTintName => "Cinder";

    public InfoRef? CurrentInfoRef => CardPanel.CurrentInfoRef;

    public InfoContext? CurrentInfoContext => null;

    public event EventHandler? Saved;

    public AccCard() : this(null, null) { }

    public AccCard(string parentCode) : this(null, parentCode) { }

    internal AccCard(AccRepo.AccRec record) : this(record, record.ParentCode) { }

    private AccCard(AccRepo.AccRec? record, string? parentCode)
    {
        InitializeComponent();
        VisuId.ApplyWindow(this);
        CardPanel.Saved += (_, _) => Saved?.Invoke(this, EventArgs.Empty);
        CardPanel.RecordChanged += (_, _) =>
        {
            UpdateSerial();
            UpdateNavigationState();
            PublishInfoSelection();
        };
        CardPanel.LoadAccount(record, parentCode);
    }

    // The account identity is a Guid in the unified chart (migration 059);
    // the serial field shows its short fragment instead of the legacy
    // sequential integer. Identity itself is the account code.
    private static string SerialText(string id)
        => string.IsNullOrWhiteSpace(id) ? "000000" : (id.Length >= 8 ? id[..8].ToUpperInvariant() : id.ToUpperInvariant());

    private void UpdateSerial()
        => TxtSerial.Text = CardPanel.Current is { } current ? SerialText(current.Id) : "000000";

    private void New_Click(object sender, RoutedEventArgs e) => CardPanel.NewAccount(null);

    private void First_Click(object sender, RoutedEventArgs e) => NavigateTo(0);
    private void Previous_Click(object sender, RoutedEventArgs e) => NavigateTo(-1);
    private void PreviousTen_Click(object sender, RoutedEventArgs e) => NavigateTo(-10);
    private void Next_Click(object sender, RoutedEventArgs e) => NavigateTo(1);
    private void NextTen_Click(object sender, RoutedEventArgs e) => NavigateTo(10);
    private void Last_Click(object sender, RoutedEventArgs e) => NavigateTo(int.MaxValue);

    private void NavigateTo(int offset)
    {
        var rows = AccRepo.LoadAll();
        if (rows.Count == 0) return;
        var index = CardPanel.Current is null ? 0 : rows.FindIndex(x => x.Id == CardPanel.Current.Id);
        if (index < 0) index = 0;
        index = offset switch
        {
            0 => 0,
            int.MaxValue => rows.Count - 1,
            -10 => Math.Max(0, index - 10),
            -1 => Math.Max(0, index - 1),
            1 => Math.Min(rows.Count - 1, index + 1),
            10 => Math.Min(rows.Count - 1, index + 10),
            _ => index
        };
        CardPanel.LoadAccount(rows[index]);
    }

    private void UpdateNavigationState()
    {
        var rows = AccRepo.LoadAll();
        if (rows.Count == 0)
        {
            BtnFirst.IsEnabled = false;
            BtnPrevious.IsEnabled = false;
            BtnPreviousTen.IsEnabled = false;
            BtnNext.IsEnabled = false;
            BtnNextTen.IsEnabled = false;
            BtnLast.IsEnabled = false;
            return;
        }

        var index = CardPanel.Current is null ? 0 : rows.FindIndex(x => x.Id == CardPanel.Current.Id);
        if (index < 0) index = 0;

        BtnFirst.IsEnabled = index > 0;
        BtnPrevious.IsEnabled = index > 0;
        BtnPreviousTen.IsEnabled = index > 0;
        BtnNext.IsEnabled = index < rows.Count - 1;
        BtnNextTen.IsEnabled = index < rows.Count - 1;
        BtnLast.IsEnabled = index < rows.Count - 1;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        // Preserve the standalone card's flow: after a successful save
        // the card is ready for the next account.
        if (CardPanel.Save())
            CardPanel.NewAccount(null);
    }

    private void Edit_Click(object sender, RoutedEventArgs e) => CardPanel.BeginEdit();

    private void Disable_Click(object sender, RoutedEventArgs e) => CardPanel.Disable();

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (CardPanel.Delete())
            Close();
    }

    private void Statement_Click(object sender, RoutedEventArgs e) => RptNav.OpenAccountStatement(this);
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void ApplyLocalizedText()
    {
        try { UiLoczr.ApplyToWindow(this); }
        catch (Exception exLoc)
        {
            AppHost.Errors.Report(ErrorCodes.WindowOperationFailed, exLoc, "AccCard.ApplyLocalizedText");
        }
        CardPanel.ApplyLanguage();
    }
}

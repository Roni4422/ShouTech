using System.Windows;
using System.Windows.Controls;
using ShouTech.App.Localization;
using ShouTech.App.Services;

namespace ShouTech.App.Views;

/// <summary>
/// The unlicensed startup message (owner directive 2026-12-02):
/// after the splash, an unlicensed program says so and offers
/// License or Continue to trial; an expired trial offers License
/// or Close with the data preserved. Plain single-surface window,
/// central styling, full RTL mirroring.
/// </summary>
public sealed class UnlicensedWin : Window
{
    public enum GateChoice
    {
        None,
        License,
        ContinueTrial
    }

    public GateChoice Choice { get; private set; } = GateChoice.None;

    public UnlicensedWin(bool trialExpired)
    {
        Width = 440;
        Height = 220;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Title = Loc.Get("License.UnlicensedTitle", "Program unlicensed");
        SetResourceReference(BackgroundProperty, "BackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(FontFamilyProperty, "ApplicationFontFamily");

        var root = new DockPanel { Margin = new Thickness(16) };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        DockPanel.SetDock(buttons, Dock.Bottom);

        var licenseButton = new Button
        {
            Content = Loc.Get("License.Activate", "License"),
            MinWidth = 110,
            Margin = new Thickness(0, 0, 8, 0),
            IsDefault = true
        };
        licenseButton.SetResourceReference(StyleProperty, "PrimaryButtonStyle");
        licenseButton.Click += (_, _) =>
        {
            Choice = GateChoice.License;
            DialogResult = true;
        };
        buttons.Children.Add(licenseButton);

        if (trialExpired)
        {
            var closeButton = new Button
            {
                Content = Loc.Get("Buttons.Cancel", "Cancel"),
                MinWidth = 110,
                IsCancel = true
            };
            closeButton.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
            buttons.Children.Add(closeButton);
        }
        else
        {
            var trialButton = new Button
            {
                Content = Loc.Get("License.ContinueTrial", "Continue to trial"),
                MinWidth = 150
            };
            trialButton.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
            trialButton.Click += (_, _) =>
            {
                Choice = GateChoice.ContinueTrial;
                DialogResult = true;
            };
            buttons.Children.Add(trialButton);
        }

        root.Children.Add(buttons);

        var message = new TextBlock
        {
            Text = trialExpired
                ? Loc.Get("License.TrialExpiredMessage", "The trial period has ended. Your data is preserved. Choose License to activate the program.")
                : Loc.Get("License.UnlicensedMessage", "This program is not licensed. Choose License to activate it, or continue with the 15-day trial."),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13
        };
        root.Children.Add(message);

        Content = root;
        VisuId.ApplyWindow(this);
        LangDirSv.ApplyToWindow(this, App.CurrentLanguageCode);
    }
}

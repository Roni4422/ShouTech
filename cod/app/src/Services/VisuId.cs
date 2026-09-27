using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using ShouTech.App.Configuration;

namespace ShouTech.App.Services
{
    /// <summary>
    /// Central visual identity manager for ShouTech ERP.
    ///
    /// ShouTech ERP uses one visual identity:
    /// Light / VisuId.xaml.
    ///
    /// This class manages the visual identity and accent colors.
    /// </summary>
    public sealed class VisuId
    {
        private const string VisuIdUri =
            "pack://application:,,,/Themes/VisuId.xaml";

        private string _accentKey = "gray";

        public event EventHandler<string>? AccentChanged;

        // ============================================================
        // Accent palettes
        // ============================================================

        private static readonly Dictionary<string, AccentPalette> Palettes =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["gray"] = new(
                    "#607D8B",
                    "#455A64",
                    "#ECEFF1",
                    "#CFD8DC",
                    "Gray"),

                ["blue"] = new(
                    "#3498DB",
                    "#21618C",
                    "#D6EAF8",
                    "#AED6F1",
                    "Blue"),

                ["green"] = new(
                    "#27AE60",
                    "#1E8449",
                    "#D5F5E3",
                    "#A9DFBF",
                    "Green"),

                ["red"] = new(
                    "#E74C3C",
                    "#B03A2E",
                    "#FADBD8",
                    "#F5B7B1",
                    "Red"),

                ["purple"] = new(
                    "#8E44AD",
                    "#6C3483",
                    "#E8DAEF",
                    "#D2B4DE",
                    "Purple"),

                ["teal"] = new(
                    "#16A085",
                    "#117864",
                    "#D1F2EB",
                    "#A3E4D7",
                    "Teal"),

                ["amber"] = new(
                    "#F39C12",
                    "#B9770E",
                    "#FCF3CF",
                    "#F9E79F",
                    "Amber"),

                ["orange"] = new(
                    "#E67E22",
                    "#D35400",
                    "#F5E6D3",
                    "#F5D5B8",
                    "Orange"),

                ["pink"] = new(
                    "#E91E63",
                    "#AD1457",
                    "#FCE4EC",
                    "#F8BBD0",
                    "Pink"),
            };

        // ============================================================
        // Public properties
        // ============================================================

        public IReadOnlyList<AccentInfo> AvailableAccents =>
            Palettes
                .Select(x => new AccentInfo
                {
                    Key = x.Key,
                    Display = x.Value.Display,
                    Primary = x.Value.Primary
                })
                .ToList();

        public string GetCurrentAccent() =>
            _accentKey;

        // ============================================================
        // Initialization
        // ============================================================

        public void Initialize()
        {
            LoadVisuId();
            ApplySavedAccent();
        }

        // ============================================================
        // Visual Identity
        // ============================================================

        public void LoadVisuId()
        {
            var app = System.Windows.Application.Current;

            if (app == null)
                return;

            var merged =
                app.Resources.MergedDictionaries;

            ResourceDictionary? current = null;

            foreach (var dictionary in merged)
            {
                if (dictionary.Contains("ThemeName"))
                {
                    current = dictionary;
                    break;
                }
            }

            if (current != null)
            {
                merged.Remove(current);
            }

            merged.Insert(
                0,
                new ResourceDictionary
                {
                    Source = new Uri(
                        VisuIdUri,
                        UriKind.Absolute)
                });
        }

        // ============================================================
        // Accent
        // ============================================================

        public void SetAccent(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            key = key
                .Trim()
                .ToLowerInvariant();

            if (!Palettes.ContainsKey(key))
            {
                key = "gray";
            }

            _accentKey = key;

            ApplyAccentInternal(key);

            try
            {
                var pref = UsrPref.Load();

                pref.AccentColor = key;

                pref.Save();
            }
            catch
            {
                // Preference persistence is non-critical.
            }

            AccentChanged?.Invoke(
                this,
                key);
        }

        public void ApplySavedAccent()
        {
            try
            {
                var pref = UsrPref.Load();

                var key =
                    string.IsNullOrWhiteSpace(pref.AccentColor)
                        ? "gray"
                        : pref.AccentColor
                            .Trim()
                            .ToLowerInvariant();

                if (!Palettes.ContainsKey(key))
                {
                    key = "gray";
                }

                _accentKey = key;

                ApplyAccentInternal(key);
            }
            catch
            {
                _accentKey = "gray";

                ApplyAccentInternal("gray");
            }
        }

        // ============================================================
        // Apply accent
        // ============================================================

        private static void ApplyAccentInternal(
            string key)
        {
            var app = System.Windows.Application.Current;

            if (app == null)
                return;

            if (!Palettes.TryGetValue(
                    key,
                    out var palette))
            {
                palette = Palettes["gray"];
            }

            // --------------------------------------------------------
            // Visual Identity
            // --------------------------------------------------------

            app.Resources["AccentPrimary"] =
                MakeBrush(palette.Primary);

            app.Resources["AccentDark"] =
                MakeBrush(palette.Dark);

            app.Resources["AccentLight"] =
                MakeBrush(palette.Light);

            app.Resources["AccentHover"] =
                MakeBrush(palette.Hover);

            // --------------------------------------------------------
            // Compatibility resources
            // Existing project files still use these names.
            // --------------------------------------------------------

            app.Resources["PrimaryBrush"] =
                MakeBrush(palette.Primary);

            app.Resources["PrimaryDarkBrush"] =
                MakeBrush(palette.Dark);

            app.Resources["PrimaryLightBrush"] =
                MakeBrush(palette.Light);

            app.Resources["PrimaryTransparentBrush"] =
                MakeBrush(
                    palette.Primary,
                    0x1A);

            app.Resources["AccentBrush"] =
                MakeBrush(palette.Primary);

            app.Resources["AccentDarkBrush"] =
                MakeBrush(palette.Dark);

            app.Resources["AccentLightBrush"] =
                MakeBrush(palette.Light);

            // --------------------------------------------------------
            // Shell
            // --------------------------------------------------------

            app.Resources["ShellStatusBarBackgroundBrush"] =
                MakeBrush(palette.Primary);
        }

        // ============================================================
        // Brush factory
        // ============================================================

        private static SolidColorBrush MakeBrush(
            string hex,
            byte alpha = 0xFF)
        {
            var color =
                (Color)ColorConverter
                    .ConvertFromString(hex)!;

            if (alpha != 0xFF)
            {
                color = Color.FromArgb(
                    alpha,
                    color.R,
                    color.G,
                    color.B);
            }

            var brush =
                new SolidColorBrush(color);

            brush.Freeze();

            return brush;
        }

        // ============================================================
        // Accent palette
        // ============================================================

        private readonly record struct AccentPalette(
            string Primary,
            string Dark,
            string Light,
            string Hover,
            string Display);
    }
}
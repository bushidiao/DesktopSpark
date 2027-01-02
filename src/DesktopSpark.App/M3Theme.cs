using System.Runtime.CompilerServices;
using System.Windows;

namespace DesktopSpark.App;

/// <summary>
/// Dynamic Material You theme applied at window level: the sampled wallpaper average is the
/// key color of a Material You scheme (<see cref="MaterialYouScheme"/>), HCT tonal palettes
/// feed every M3 role, surfaces come from the neutral ladder. Shared by the settings and the
/// app-settings dialogs so both follow the same key color. MDIX controls get the same key
/// color through CustomColorTheme (MDIX derives its palettes via HCT).
/// </summary>
internal static class M3Theme
{
    private static readonly ConditionalWeakTable<Window, ResourceDictionary> Overrides = new();

    /// <summary>Resamples the wallpaper and (re)builds the window-level role overrides.</summary>
    public static void Apply(Window window)
    {
        string? seed = OverlayWindow.SampleWallpaperAverageColor();
        if (seed is null || System.Windows.Media.ColorConverter.ConvertFromString(seed) is not System.Windows.Media.Color c)
        {
            return; // keep the baseline scheme when no wallpaper resolves
        }

        bool light = IsLightTheme();
        MaterialYouScheme scheme = MaterialYouScheme.Create(Argb(c), !light);

        MaterialDesignThemes.Wpf.CustomColorTheme? colorTheme = FindColorTheme(window);
        if (colorTheme is not null)
        {
            // BaseTheme must follow the surface actually rendered (wallpaper-sampled scheme),
            // not the OS registry theme: a dark wallpaper scheme on a light OS would otherwise
            // leave MD-styled controls painting dark text on the dark shell.
            int scHigh = scheme.ScHigh;
            double surfaceLuminance = 0.2126 * ((scHigh >> 16) & 255)
                                   + 0.7152 * ((scHigh >> 8) & 255)
                                   + 0.0722 * (scHigh & 255);
            colorTheme.BaseTheme = surfaceLuminance > 140
                ? MaterialDesignThemes.Wpf.BaseTheme.Light
                : MaterialDesignThemes.Wpf.BaseTheme.Dark;
            colorTheme.PrimaryColor = c;
            colorTheme.SecondaryColor = FromArgb(scheme.SecondaryKey);
        }

        ResourceDictionary dict = Overrides.GetValue(window, static w => new ResourceDictionary());
        dict.Clear();
        dict["M3.Primary"] = Brush(scheme.Primary);
        dict["M3.OnPrimary"] = Brush(scheme.OnPrimary);
        dict["M3.PrimaryContainer"] = Brush(scheme.PrimaryContainer);
        dict["M3.OnPrimaryContainer"] = Brush(scheme.OnPrimaryContainer);
        dict["M3.Surface"] = Brush(scheme.Surface);
        dict["M3.SurfaceDim"] = Brush(scheme.SurfaceDim);
        dict["M3.SurfaceBright"] = Brush(scheme.SurfaceBright);
        dict["M3.SC.Lowest"] = Brush(scheme.ScLowest);
        dict["M3.SC.Low"] = Brush(scheme.ScLow);
        dict["M3.SC.Container"] = Brush(scheme.ScContainer);
        dict["M3.SC.High"] = Brush(scheme.ScHigh);
        dict["M3.SC.Highest"] = Brush(scheme.ScHighest);
        dict["M3.SurfaceVariant"] = Brush(scheme.ScHighest); // 2025 remap
        dict["M3.OnSurface"] = Brush(scheme.OnSurface);
        dict["M3.OnSurfaceVariant"] = Brush(scheme.OnSurfaceVariant);
        dict["M3.Outline"] = Brush(scheme.Outline);
        dict["M3.OutlineVariant"] = Brush(scheme.OutlineVariant);
        dict["M3.InverseSurface"] = Brush(scheme.InverseSurface);
        dict["M3.InverseOnSurface"] = Brush(scheme.InverseOnSurface);
        if (!window.Resources.MergedDictionaries.Contains(dict))
        {
            window.Resources.MergedDictionaries.Add(dict);
        }
    }

    public static bool IsLightTheme()
    {
        try
        {
            using Microsoft.Win32.RegistryKey? key =
                Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? value = key?.GetValue("AppsUseLightTheme");
            return value is null || value is int i && i != 0;
        }
        catch
        {
            return true;
        }
    }

    private static int Argb(System.Windows.Media.Color c) =>
        (255 << 24) | (c.R << 16) | (c.G << 8) | c.B;

    private static System.Windows.Media.SolidColorBrush Brush(int argb) => new(
        System.Windows.Media.Color.FromRgb(
            (byte)((argb >> 16) & 255), (byte)((argb >> 8) & 255), (byte)(argb & 255)));

    private static System.Windows.Media.Color FromArgb(int argb) =>
        System.Windows.Media.Color.FromRgb(
            (byte)((argb >> 16) & 255), (byte)((argb >> 8) & 255), (byte)(argb & 255));

    private static MaterialDesignThemes.Wpf.CustomColorTheme? FindColorTheme(Window window)
    {
        // BAML flattening puts the CustomColorTheme directly in Window.Resources.MergedDictionaries
        // (the XAML's outer ResourceDictionary IS Window.Resources); also scan one level deeper.
        foreach (ResourceDictionary top in window.Resources.MergedDictionaries)
        {
            if (top is MaterialDesignThemes.Wpf.CustomColorTheme cct)
            {
                return cct;
            }
            foreach (ResourceDictionary inner in top.MergedDictionaries)
            {
                if (inner is MaterialDesignThemes.Wpf.CustomColorTheme cct2)
                {
                    return cct2;
                }
            }
        }
        return null;
    }
}
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopSpark.App;

/// <summary>Border look-and-behaviour knobs, loaded from JSON at startup (P0: no settings UI).</summary>
public sealed class FrameSettings
{
    public const string ConfigFileName = "config.json";

    /// <summary>Default border band thickness in physical pixels (sides without an override).</summary>
    public int Thickness { get; set; } = 9;

    /// <summary>Per-side thickness overrides in physical pixels; null = use <see cref="Thickness"/>.</summary>
    [JsonPropertyName("thicknessTop")] public int? ThicknessTop { get; set; }

    [JsonPropertyName("thicknessRight")] public int? ThicknessRight { get; set; }

    [JsonPropertyName("thicknessBottom")] public int? ThicknessBottom { get; set; }

    [JsonPropertyName("thicknessLeft")] public int? ThicknessLeft { get; set; }

    public int TopThickness => ThicknessTop ?? Thickness;
    public int RightThickness => ThicknessRight ?? Thickness;
    public int BottomThickness => ThicknessBottom ?? Thickness;
    public int LeftThickness => ThicknessLeft ?? Thickness;

    /// <summary>Inner-hole corner rounding in physical pixels (outer rounding auto-grows by the max side thickness).</summary>
    public int CornerRadius { get; set; } = 24;

    /// <summary>Border colour, #RRGGBB or #AARRGGBB.</summary>
    public string Color { get; set; } = "#000000";

    /// <summary>Border opacity, 0..1.</summary>
    [JsonPropertyName("opacity")] public double Opacity { get; set; } = 1.0;

    /// <summary>Click-through: overlay never receives mouse input.</summary>
    public bool ClickThrough { get; set; } = true;

    /// <summary>Uniform thickness mode: one value drives every side (per-side overrides cleared).</summary>
    public bool UniformThickness { get; set; } = true;

    /// <summary>Per-app thickness mode: when on, the focused app's (or desktop's) rule replaces the base per-side thickness.</summary>
    [JsonPropertyName("appThicknessEnabled")] public bool AppThicknessEnabled { get; set; } = false;

    /// <summary>Uniform thickness (physical px) used while the desktop is focused; null = base thickness.</summary>
    [JsonPropertyName("desktopThickness")] public int? DesktopThickness { get; set; }

    /// <summary>Per-app thickness rules: lowercase exe name (e.g. "chrome.exe") → uniform thickness (physical px).</summary>
    [JsonPropertyName("appThickness")] public Dictionary<string, int> AppThickness { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Thickness rule for a focus key ("desktop" or a lowercase exe name);
    /// null = no rule applies (use the base per-side thickness).
    /// </summary>
    public int? ResolveAppThickness(string? focusKey)
    {
        if (!AppThicknessEnabled || string.IsNullOrEmpty(focusKey))
        {
            return null;
        }

        return focusKey == "desktop"
            ? DesktopThickness
            : AppThickness.TryGetValue(focusKey, out int thickness) ? thickness : null;
    }

    /// <summary>Border colour follows the sampled average colour of the desktop backdrop.</summary>
    public bool WallpaperColor { get; set; }

    /// <summary>Draw a frame on every monitor.</summary>
    public bool AllMonitors { get; set; } = true;

    /// <summary>UI language: "en" (default) or "zh", switched in the app-settings dialog.</summary>
    public string Language { get; set; } = "en";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopSpark", ConfigFileName);

    /// <summary>Loads the AppData config; falls back to a copy next to the executable; writes defaults if neither exists.</summary>
    public static FrameSettings Load()
    {
        foreach (string path in new[] { ConfigPath, Path.Combine(AppContext.BaseDirectory, ConfigFileName) })
        {
            try
            {
                if (File.Exists(path))
                {
                    FrameSettings? loaded = JsonSerializer.Deserialize<FrameSettings>(File.ReadAllText(path), JsonOptions);
                    if (loaded is not null)
                    {
                        return loaded;
                    }
                }
            }
            catch (JsonException)
            {
                // fall through to defaults
            }
        }

        var defaults = new FrameSettings();
        defaults.Save(ConfigPath);
        return defaults;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
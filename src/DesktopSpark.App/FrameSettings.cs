using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopSpark.App;

/// <summary>
/// One widget placed on a border edge: which widget (by id), where along the edge it sits,
/// how its size relates to the band thickness, and per-placement settings. Stored per profile.
/// </summary>
public sealed class WidgetPlacement
{
    /// <summary>Widget id (e.g. "clock") matching a registered plugin; blank = unconfigured slot.</summary>
    [JsonPropertyName("widgetId")] public string WidgetId { get; set; } = "";

    /// <summary>Edge the widget sits on: "top", "right", "bottom" or "left".</summary>
    [JsonPropertyName("edge")] public string Edge { get; set; } = "top";

    /// <summary>Position along the edge, normalized 0..1.</summary>
    [JsonPropertyName("offset")] public double Offset { get; set; } = 0.5;

    /// <summary>Manual vertical nudge in DIPs (positive = down), applied to the widget rect.</summary>
    [JsonPropertyName("vOffset")] public double VOffset { get; set; } = 0;

    /// <summary>
    /// Cross-edge anchor: "borderInner" (default) sits the widget flush against the screen edge,
    /// "borderOuter" flush against the band's outer edge toward the screen centre. Extension
    /// direction is derived from the actual edge. Unknown/legacy values fall back to borderInner.
    /// </summary>
    [JsonPropertyName("anchor")] public string Anchor { get; set; } = "borderInner";

    /// <summary>Whether the band-thickness-direction size follows the edge's effective thickness.</summary>
    [JsonPropertyName("followThickness")] public bool FollowThickness { get; set; } = true;

    /// <summary>When following thickness: band-thickness-direction size = effective thickness (DIP) x factor.</summary>
    [JsonPropertyName("sizeFactor")] public double SizeFactor { get; set; } = 1.0;

    /// <summary>When not following thickness: band-thickness-direction size in physical pixels.</summary>
    [JsonPropertyName("size")] public double Size { get; set; } = 32;

    /// <summary>Per-placement settings for this widget instance (values stored as strings).</summary>
    [JsonPropertyName("settings")]
    public Dictionary<string, string> Settings
    {
        get => _settings;
        set => _settings = value ?? new(StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _settings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Deep copy with a fresh settings dictionary.</summary>
    public WidgetPlacement Clone() => new()
    {
        WidgetId = WidgetId,
        Edge = Edge,
        Offset = Offset,
        VOffset = VOffset,
        Anchor = Anchor,
        FollowThickness = FollowThickness,
        SizeFactor = SizeFactor,
        Size = Size,
        Settings = new Dictionary<string, string>(_settings, StringComparer.OrdinalIgnoreCase),
    };
}

/// <summary>
/// One complete visual plan for the border band: thickness (uniform or per-side),
/// corner rounding, colour (fixed or wallpaper-sampled), opacity and click-through.
/// A plan applies as a whole whenever its focus key becomes active.
/// </summary>
public sealed class Profile
{
    /// <summary>Uniform thickness mode: one value drives every side (per-side overrides cleared).</summary>
    [JsonPropertyName("uniformThickness")] public bool UniformThickness { get; set; } = true;

    /// <summary>Default border band thickness in physical pixels (sides without an override).</summary>
    [JsonPropertyName("thickness")] public int Thickness { get; set; } = 2;

    /// <summary>Per-side thickness overrides in physical pixels; null = use <see cref="Thickness"/>.</summary>
    [JsonPropertyName("thicknessTop")] public int? ThicknessTop { get; set; }

    [JsonPropertyName("thicknessRight")] public int? ThicknessRight { get; set; }

    [JsonPropertyName("thicknessBottom")] public int? ThicknessBottom { get; set; }

    [JsonPropertyName("thicknessLeft")] public int? ThicknessLeft { get; set; }

    [JsonIgnore] public int TopThickness => ThicknessTop ?? Thickness;

    [JsonIgnore] public int RightThickness => ThicknessRight ?? Thickness;

    [JsonIgnore] public int BottomThickness => ThicknessBottom ?? Thickness;

    [JsonIgnore] public int LeftThickness => ThicknessLeft ?? Thickness;

    /// <summary>Uniform corner-radius mode: one value drives all four corners (per-corner overrides cleared).</summary>
    [JsonPropertyName("uniformCorner")] public bool UniformCorner { get; set; } = true;

    /// <summary>Corner rounding in physical pixels: the uniform value, and the fallback for corners without an override.</summary>
    [JsonPropertyName("cornerRadius")] public int CornerRadius { get; set; } = 24;

    /// <summary>Per-corner rounding overrides in physical pixels (only when <see cref="UniformCorner"/> is off); null = <see cref="CornerRadius"/>.</summary>
    [JsonPropertyName("cornerRadiusTopLeft")] public int? CornerRadiusTopLeft { get; set; }

    [JsonPropertyName("cornerRadiusTopRight")] public int? CornerRadiusTopRight { get; set; }

    [JsonPropertyName("cornerRadiusBottomRight")] public int? CornerRadiusBottomRight { get; set; }

    [JsonPropertyName("cornerRadiusBottomLeft")] public int? CornerRadiusBottomLeft { get; set; }

    /// <summary>Effective per-corner rounding (uniform mode collapses every corner onto <see cref="CornerRadius"/>).</summary>
    public int EffectiveCornerRadiusTopLeft => UniformCorner ? CornerRadius : CornerRadiusTopLeft ?? CornerRadius;

    public int EffectiveCornerRadiusTopRight => UniformCorner ? CornerRadius : CornerRadiusTopRight ?? CornerRadius;

    public int EffectiveCornerRadiusBottomRight => UniformCorner ? CornerRadius : CornerRadiusBottomRight ?? CornerRadius;

    public int EffectiveCornerRadiusBottomLeft => UniformCorner ? CornerRadius : CornerRadiusBottomLeft ?? CornerRadius;

    // Per-option "follow default" flags (only meaningful on non-default profiles): when set,
    // the overlay renders the default profile's value for that option and the settings GUI
    // grays the field out. Resolved by FrameSettings.EffectiveProfile.
    [JsonPropertyName("followThickness")] public bool FollowThickness { get; set; }

    [JsonPropertyName("followCornerRadius")] public bool FollowCornerRadius { get; set; }

    [JsonPropertyName("followColor")] public bool FollowColor { get; set; }

    [JsonPropertyName("followWallpaperColor")] public bool FollowWallpaperColor { get; set; }

    [JsonPropertyName("followOpacity")] public bool FollowOpacity { get; set; }

    [JsonPropertyName("followClickThrough")] public bool FollowClickThrough { get; set; }

    [JsonPropertyName("followWidgets")] public bool FollowWidgets { get; set; }

    /// <summary>Border colour, #RRGGBB or #AARRGGBB.</summary>
    [JsonPropertyName("color")] public string Color { get; set; } = "#000000";

    /// <summary>Border opacity, 0..1.</summary>
    [JsonPropertyName("opacity")] public double Opacity { get; set; } = 1.0;

    /// <summary>Click-through: overlay never receives mouse input.</summary>
    [JsonPropertyName("clickThrough")] public bool ClickThrough { get; set; } = true;

    /// <summary>Border colour follows the sampled average colour of the desktop backdrop.</summary>
    [JsonPropertyName("wallpaperColor")] public bool WallpaperColor { get; set; }

    /// <summary>Widget placements on the border; empty list when the profile has none.</summary>
    [JsonPropertyName("widgets")] public List<WidgetPlacement> Widgets { get; set; } = new();
}

/// <summary>
/// Persisted configuration: one default plan, an optional desktop plan, and per-app plans
/// keyed by lowercase exe name. Loaded from JSON at startup; the settings GUI edits the
/// live instance and saves it back.
/// </summary>
public sealed class FrameSettings
{
    public const string ConfigFileName = "config.json";

    /// <summary>UI language: "zh" (default) or "en", switched in the app-settings dialog.</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = "zh";

    /// <summary>Draw a frame on every monitor.</summary>
    [JsonPropertyName("allMonitors")] public bool AllMonitors { get; set; } = true;

    /// <summary>The plan used when no app or desktop plan applies (focus key null / unknown exe).</summary>
    [JsonPropertyName("default")] public Profile DefaultProfile { get; set; } = new();

    /// <summary>Optional plan applied while the desktop itself is focused; null = fall back to the default.</summary>
    [JsonPropertyName("desktop")] public Profile? DesktopProfile { get; set; } = SeedDesktopProfile();

    /// <summary>Fresh-install desktop plan: 50px top band with the audio-spectrum and clock widgets.</summary>
    private static Profile SeedDesktopProfile() => new()
    {
        UniformThickness = false,
        Thickness = 2,
        ThicknessTop = 50,
        UniformCorner = true,
        CornerRadius = 24,
        Color = "#000000",
        Opacity = 1.0,
        ClickThrough = true,
        WallpaperColor = false,
        Widgets = new List<WidgetPlacement>
        {
            new()
            {
                WidgetId = "audio-viz",
                Edge = "top",
                Offset = 0.5,
                Anchor = "borderInner",
                FollowThickness = true,
                SizeFactor = 1.0,
                Settings = new Dictionary<string, string>
                {
                    ["barCount"] = "24",
                    ["smoothing"] = "75",
                    ["style"] = "底部对齐",
                    ["gain"] = "1",
                    ["color"] = "#ffffff",
                },
            },
            new()
            {
                WidgetId = "clock",
                Edge = "top",
                Offset = 0.5,
                Anchor = "borderInner",
                FollowThickness = true,
                SizeFactor = 1.0,
                Settings = new Dictionary<string, string>
                {
                    ["sizePercent"] = "55",
                    ["transition"] = "blur",
                    ["weight"] = "Normal",
                    ["format"] = "HH:mm:ss",
                    ["font"] = "Segoe UI",
                },
            },
        },
    };

    /// <summary>Per-app plans: lowercase exe name (e.g. "chrome.exe") → plan.</summary>
    [JsonPropertyName("apps")] public Dictionary<string, Profile> AppProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves the plan for a focus key ("desktop", lowercase exe name, or null):
    /// the app plan when one hits, else the desktop plan when the key is "desktop" and one
    /// exists, else the default plan.
    /// </summary>
    public Profile ResolveProfile(string? focusKey)
    {
        if (!string.IsNullOrEmpty(focusKey))
        {
            if (AppProfiles.TryGetValue(focusKey, out Profile? profile))
            {
                return profile;
            }

            if (focusKey == FocusTracker.DesktopKey && DesktopProfile is not null)
            {
                return DesktopProfile;
            }
        }

        return DefaultProfile;
    }

    /// <summary>
    /// The profile actually rendered for a focus key: the resolved plan, with every option
    /// flagged "follow default" (on non-default plans) replaced by the default plan's value.
    /// </summary>
    public Profile EffectiveProfile(string? focusKey)
    {
        Profile profile = ResolveProfile(focusKey);
        if (ReferenceEquals(profile, DefaultProfile))
        {
            return profile;
        }

        Profile eff = Clone(profile);
        Profile def = DefaultProfile;
        if (profile.FollowThickness)
        {
            eff.UniformThickness = def.UniformThickness;
            eff.Thickness = def.Thickness;
            eff.ThicknessTop = def.ThicknessTop;
            eff.ThicknessRight = def.ThicknessRight;
            eff.ThicknessBottom = def.ThicknessBottom;
            eff.ThicknessLeft = def.ThicknessLeft;
        }

        if (profile.FollowCornerRadius)
        {
            eff.UniformCorner = def.UniformCorner;
            eff.CornerRadius = def.CornerRadius;
            eff.CornerRadiusTopLeft = def.CornerRadiusTopLeft;
            eff.CornerRadiusTopRight = def.CornerRadiusTopRight;
            eff.CornerRadiusBottomRight = def.CornerRadiusBottomRight;
            eff.CornerRadiusBottomLeft = def.CornerRadiusBottomLeft;
        }

        if (profile.FollowColor)
        {
            eff.Color = def.Color;
        }

        if (profile.FollowWallpaperColor)
        {
            eff.WallpaperColor = def.WallpaperColor;
        }

        if (profile.FollowOpacity)
        {
            eff.Opacity = def.Opacity;
        }

        if (profile.FollowClickThrough)
        {
            eff.ClickThrough = def.ClickThrough;
        }

        if (profile.FollowWidgets)
        {
            eff.Widgets = def.Widgets?.Select(w => w.Clone()).ToList() ?? new List<WidgetPlacement>();
        }

        return eff;
    }

    /// <summary>Field-by-field copy of a profile (used for desktop-slot cloning and follow-default merging).</summary>
    public static Profile Clone(Profile source) => new()
    {
        UniformThickness = source.UniformThickness,
        Thickness = source.Thickness,
        ThicknessTop = source.ThicknessTop,
        ThicknessRight = source.ThicknessRight,
        ThicknessBottom = source.ThicknessBottom,
        ThicknessLeft = source.ThicknessLeft,
        UniformCorner = source.UniformCorner,
        CornerRadius = source.CornerRadius,
        CornerRadiusTopLeft = source.CornerRadiusTopLeft,
        CornerRadiusTopRight = source.CornerRadiusTopRight,
        CornerRadiusBottomRight = source.CornerRadiusBottomRight,
        CornerRadiusBottomLeft = source.CornerRadiusBottomLeft,
        FollowThickness = source.FollowThickness,
        FollowCornerRadius = source.FollowCornerRadius,
        FollowColor = source.FollowColor,
        FollowWallpaperColor = source.FollowWallpaperColor,
        FollowOpacity = source.FollowOpacity,
        FollowClickThrough = source.FollowClickThrough,
        FollowWidgets = source.FollowWidgets,
        Color = source.Color,
        Opacity = source.Opacity,
        ClickThrough = source.ClickThrough,
        WallpaperColor = source.WallpaperColor,
        Widgets = source.Widgets?.Select(w => w.Clone()).ToList() ?? new List<WidgetPlacement>(),
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly string ActivePathStorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopSpark", "config-path.txt");

    private static string? _activeConfigPath;

    /// <summary>The conventional AppData config location used when no custom path was chosen.</summary>
    public static string DefaultConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopSpark", ConfigFileName);

    /// <summary>
    /// The config file the app currently reads from and writes back to. Defaults to
    /// <see cref="DefaultConfigPath"/>; <see cref="SetConfigPath"/> points it at a user-chosen
    /// location (persisted across restarts via <see cref="ActivePathStorePath"/>).
    /// </summary>
    public static string ConfigPath => _activeConfigPath ?? DefaultConfigPath;

    /// <summary>Makes <paramref name="path"/> the active config file and persists the choice.</summary>
    public static void SetConfigPath(string path)
    {
        _activeConfigPath = path;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ActivePathStorePath)!);
            File.WriteAllText(ActivePathStorePath, path);
        }
        catch (IOException)
        {
            // persistence is best-effort; the in-memory active path still applies this session
        }
    }

    private static string? LoadPersistedActivePath()
    {
        try
        {
            if (File.Exists(ActivePathStorePath))
            {
                string stored = File.ReadAllText(ActivePathStorePath).Trim();
                if (stored.Length > 0)
                {
                    return stored;
                }
            }
        }
        catch (IOException)
        {
        }

        return null;
    }

    /// <summary>
    /// Loads the active config (honouring a persisted custom path); falls back to a copy next
    /// to the executable; writes defaults to the active path if neither exists.
    /// </summary>
    public static FrameSettings Load()
    {
        _activeConfigPath = LoadPersistedActivePath();
        foreach (string path in new[] { ConfigPath, Path.Combine(AppContext.BaseDirectory, ConfigFileName) })
        {
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    FrameSettings? loaded = JsonSerializer.Deserialize<FrameSettings>(json, JsonOptions);
                    if (loaded is not null)
                    {
                        MigrateLegacyFlatKeys(loaded, json);
                        NormalizeWidgets(loaded);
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

    /// <summary>
    /// Migrates pre-profile configs: when the raw JSON has no "default" property, the old
    /// flat knobs (thickness / per-side overrides / cornerRadius / color / opacity /
    /// clickThrough / uniformThickness / wallpaperColor) are mapped onto DefaultProfile, and
    /// each old appThickness rule becomes a Profile carrying just that thickness in
    /// AppProfiles (desktopThickness becomes the desktop plan, both only while the old
    /// appThicknessEnabled switch was on). A config that already has "default" is untouched.
    /// </summary>
    private static void MigrateLegacyFlatKeys(FrameSettings settings, string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || TryGetProperty(root, "default", out _))
            {
                return; // new schema already in place
            }

            Profile profile = settings.DefaultProfile;
            if (TryGetProperty(root, "thickness", out JsonElement thickness) && thickness.ValueKind == JsonValueKind.Number)
            {
                profile.Thickness = thickness.GetInt32();
            }

            if (TryGetProperty(root, "thicknessTop", out JsonElement top) && top.ValueKind == JsonValueKind.Number)
            {
                profile.ThicknessTop = top.GetInt32();
            }

            if (TryGetProperty(root, "thicknessRight", out JsonElement right) && right.ValueKind == JsonValueKind.Number)
            {
                profile.ThicknessRight = right.GetInt32();
            }

            if (TryGetProperty(root, "thicknessBottom", out JsonElement bottom) && bottom.ValueKind == JsonValueKind.Number)
            {
                profile.ThicknessBottom = bottom.GetInt32();
            }

            if (TryGetProperty(root, "thicknessLeft", out JsonElement left) && left.ValueKind == JsonValueKind.Number)
            {
                profile.ThicknessLeft = left.GetInt32();
            }

            if (TryGetProperty(root, "cornerRadius", out JsonElement radius) && radius.ValueKind == JsonValueKind.Number)
            {
                profile.CornerRadius = radius.GetInt32();
            }

            if (TryGetProperty(root, "color", out JsonElement color) && color.ValueKind == JsonValueKind.String)
            {
                profile.Color = color.GetString() ?? profile.Color;
            }

            if (TryGetProperty(root, "opacity", out JsonElement opacity) && opacity.ValueKind == JsonValueKind.Number)
            {
                profile.Opacity = opacity.GetDouble();
            }

            if (TryGetProperty(root, "clickThrough", out JsonElement clickThrough) &&
                (clickThrough.ValueKind == JsonValueKind.True || clickThrough.ValueKind == JsonValueKind.False))
            {
                profile.ClickThrough = clickThrough.GetBoolean();
            }

            if (TryGetProperty(root, "uniformThickness", out JsonElement uniform) &&
                (uniform.ValueKind == JsonValueKind.True || uniform.ValueKind == JsonValueKind.False))
            {
                profile.UniformThickness = uniform.GetBoolean();
            }

            if (TryGetProperty(root, "wallpaperColor", out JsonElement wallpaper) &&
                (wallpaper.ValueKind == JsonValueKind.True || wallpaper.ValueKind == JsonValueKind.False))
            {
                profile.WallpaperColor = wallpaper.GetBoolean();
            }

            bool appThicknessEnabled = TryGetProperty(root, "appThicknessEnabled", out JsonElement enabled) &&
                enabled.ValueKind == JsonValueKind.True;
            if (!appThicknessEnabled)
            {
                return; // old per-app rules were off: the default plan covers everything
            }

            if (TryGetProperty(root, "desktopThickness", out JsonElement desktop) && desktop.ValueKind == JsonValueKind.Number)
            {
                settings.DesktopProfile = new Profile { Thickness = desktop.GetInt32() };
            }

            if (TryGetProperty(root, "appThickness", out JsonElement apps) && apps.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty rule in apps.EnumerateObject())
                {
                    if (rule.Value.ValueKind == JsonValueKind.Number)
                    {
                        settings.AppProfiles[rule.Name] = new Profile { Thickness = rule.Value.GetInt32() };
                    }
                }
            }
        }
        catch (JsonException)
        {
            // malformed legacy JSON: keep whatever the deserializer produced
        }
    }

    /// <summary>
    /// Guards against nulls in hand-edited or legacy JSON: missing widget lists, null settings
    /// maps and blank edges get sane defaults so renderers never see null.
    /// </summary>
    private static void NormalizeWidgets(FrameSettings settings)
    {
        settings.AppProfiles ??= new(StringComparer.OrdinalIgnoreCase);
        List<Profile> profiles = [settings.DefaultProfile];
        if (settings.DesktopProfile is not null)
        {
            profiles.Add(settings.DesktopProfile);
        }

        profiles.AddRange(settings.AppProfiles.Values);
        foreach (Profile profile in profiles)
        {
            profile.Widgets ??= new();
            for (int i = profile.Widgets.Count - 1; i >= 0; i--)
            {
                WidgetPlacement? widget = profile.Widgets[i];
                if (widget is null)
                {
                    profile.Widgets.RemoveAt(i);
                    continue;
                }

                widget.Settings ??= new(StringComparer.OrdinalIgnoreCase);
                if (string.IsNullOrWhiteSpace(widget.Edge))
                {
                    widget.Edge = "top";
                }

                if (string.IsNullOrWhiteSpace(widget.Anchor))
                {
                    widget.Anchor = "borderInner";
                }
            }
        }
    }

    /// <summary>Case-insensitive root property lookup (legacy configs mix camelCase and PascalCase keys).</summary>
    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
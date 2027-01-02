using System.Windows.Media;
using DesktopSpark.Interop;
using DesktopSpark.Widgets;
using MediaColor = System.Windows.Media.Color;

namespace DesktopSpark.App;

/// <summary>
/// Owns every widget host window on one monitor. <see cref="Sync"/> reconciles the host slots
/// with the effective profile's placements (index-aligned, reused by value comparison since
/// EffectiveProfile clones placements on every call), computes each placement's physical rect
/// from the band geometry, and keeps the hosts' widget environments (thickness + band colour)
/// current. Hosts are always clickable, independent of the overlay's click-through setting.
/// </summary>
public sealed class WidgetLayer : IDisposable
{
    private readonly MonitorDescriptor _monitor;
    private readonly WinRect _bounds; // the overlay's physical rect (= monitor bounds)
    private readonly List<WidgetHostWindow?> _slots = new();

    // Per-slot signature of widget id + edge + settings content. EffectiveProfile returns the
    // DefaultProfile un-cloned, so placements arrive by reference and Matches() would compare
    // the same object with itself; the signature catches settings edits (weight etc.) so the
    // host is rebuilt and the widget re-reads them live.
    private readonly List<string> _sigSlots = new();

    // Last colour spec pushed to the hosts, so UpdateColor only fires on real changes.
    private string _colorSpec = "#000000";

    // Mirrors the overlay's visibility: hosts created while the overlay is hidden stay hidden
    // until SetVisible(true) shows them (they are then positioned by their own SourceInitialized).
    private bool _visible = true;

    // Keeps hosts at the top of the topmost band: the taskbar (also topmost) can be raised above
    // a host at any time and cover the part of the band it occupies, making a widget there
    // invisible and unclickable until re-raised.
    private readonly System.Windows.Threading.DispatcherTimer _topMostTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250),
    };

    public WidgetLayer(MonitorDescriptor monitor, WinRect bounds)
    {
        _monitor = monitor;
        _bounds = bounds;
        _topMostTimer.Tick += (_, _) => ReassertTopMost();
        _topMostTimer.Start();
    }

    /// <summary>
    /// Reconciles the slots with <paramref name="profile"/>'s placements: reuses a host when the
    /// widget id, edge and settings match (context edge/settings are immutable, so anything else
    /// rebuilds), disposes surplus slots, creates missing ones. Thickness changes animate with the
    /// band when <paramref name="animate"/> is set; the very first placement of a host never does.
    /// </summary>
    public void Sync(Profile profile, bool animate, bool pulse = false)
    {
        IReadOnlyList<WidgetPlacement> placements = profile.Widgets ?? new List<WidgetPlacement>();

        while (_slots.Count > placements.Count)
        {
            int last = _slots.Count - 1;
            // Blur + fade out before disposal so a plan switch that drops widgets (e.g. no
            // widgets in the newly focused app's plan) doesn't pop them off the band instantly.
            _slots[last]?.BlurOutAndDispose();
            _slots.RemoveAt(last);
            _sigSlots.RemoveAt(last);
        }

        while (_slots.Count < placements.Count)
        {
            _slots.Add(null);
            _sigSlots.Add(string.Empty);
        }

        double scale = Win32.GetMonitorDpi(_monitor.Handle) / 96.0;
        if (scale <= 0)
        {
            scale = 1.0;
        }

        MediaColor borderColor = ParseColor(_colorSpec);
        var environment = new WidgetEnvironment
        {
            ThicknessDip = 0, // replaced per edge below
            BorderColor = borderColor,
            ForegroundColor = WidgetColors.ContrastForeground(borderColor),
        };

        for (int i = 0; i < placements.Count; i++)
        {
            WidgetPlacement placement = placements[i];
            try
            {
            SyncOne(profile, placements, i, scale, animate, pulse, environment);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WidgetLayer Sync slot {i} edge={placement.Edge} threw: {ex.Message}");
            }
        }
    }

    private void SyncOne(Profile profile, IReadOnlyList<WidgetPlacement> placements, int i, double scale, bool animate, bool pulse, WidgetEnvironment environment)
    {
        WidgetPlacement placement = placements[i];
        WidgetHostWindow? host = _slots[i];
        string sig = PlacementSignature(placement);

        WidgetDescriptor? descriptor = WidgetRegistry.Find(placement.WidgetId);
        if (descriptor is null)
        {
            _slots[i] = null;
            _sigSlots[i] = string.Empty;
            return; // unregistered widget: empty slot, never crash
        }

        if (host is not null && _sigSlots[i] == sig)
        {
            host.Placement = placement;
            host.UpdateEnvironment(WithThickness(environment, BandDip(profile, placement, scale)));
            MoveTo(host, profile, placement, scale, animate);
            if (pulse)
            {
                host.PlayBlurPulseIn(); // plan switch: blur pulse in place, no hide/re-show
            }

            return;
        }

        if (host is not null && string.Equals(host.Placement.Edge, placement.Edge, StringComparison.OrdinalIgnoreCase))
        {
            // Plan switch kept the widget on the same edge: swap the view in place so it
            // never hides and re-shows; only settings/environment refresh, with a blur pulse.
            host.SwapView(descriptor, placement,
                WithThickness(environment, BandDip(profile, placement, scale)));
            MoveTo(host, profile, placement, scale, animate);
            if (pulse)
            {
                host.PlayBlurPulseIn();
            }

            _sigSlots[i] = sig;
            return;
        }

        // Edge changed or first placement: blur away the outgoing host, create fresh.
        host?.BlurOutAndDispose();
        _slots[i] = null;

        var created = new WidgetHostWindow(descriptor, placement,
            WithThickness(environment, BandDip(profile, placement, scale)));
        MoveTo(created, profile, placement, scale, animate: false); // first placement: no animation
        if (_visible)
        {
            created.Show();
        }

        created.ReassertTopMost(); // land above the taskbar immediately, not only at the next timer tick
        _slots[i] = created;
        _sigSlots[i] = sig;
    }

    /// <summary>Stable fingerprint of everything the widget reads at build time.</summary>
    private static string PlacementSignature(WidgetPlacement placement)
    {
        string settings = string.Join(",", placement.Settings
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}"));
        return $"{placement.WidgetId}|{placement.Edge}|{settings}";
    }

    /// <summary>Wallpaper sampling changed the band colour: refresh every host's environment.</summary>
    public void UpdateColor(string colorSpec)
    {
        if (string.Equals(colorSpec, _colorSpec, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _colorSpec = colorSpec;
        MediaColor borderColor = ParseColor(colorSpec);
        foreach (WidgetHostWindow? host in _slots)
        {
            if (host is null)
            {
                continue;
            }

            host.UpdateEnvironment(new WidgetEnvironment
            {
                ThicknessDip = host.Context.Environment.ThicknessDip,
                BorderColor = borderColor,
                ForegroundColor = WidgetColors.ContrastForeground(borderColor),
            });
        }
    }

    /// <summary>Shows/hides every host together with its overlay (Ctrl+Alt+V).</summary>
    public void SetVisible(bool visible)
    {
        _visible = visible;
        foreach (WidgetHostWindow? host in _slots)
        {
            host?.SetVisible(visible);
        }

        if (visible)
        {
            ReassertTopMost();
        }
    }

    public void Dispose()
    {
        _topMostTimer.Stop();
        foreach (WidgetHostWindow? host in _slots)
        {
            host?.Dispose();
        }

        _slots.Clear();
    }

    /// <summary>Timer tick: re-raise every visible host above other topmost windows (e.g. taskbar).</summary>
    private void ReassertTopMost()
    {
        if (!_visible)
        {
            return;
        }

        foreach (WidgetHostWindow? host in _slots)
        {
            host?.ReassertTopMost();
        }
    }

    /// <summary>Placement identity for slot reuse: same widget (id, case-insensitive), edge and settings content.</summary>
    private static bool Matches(WidgetPlacement? current, WidgetPlacement target)
    {
        if (current is null)
        {
            return false;
        }

        if (!string.Equals(current.WidgetId?.Trim(), target.WidgetId?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(WidgetHostWindow.NormalizeEdge(current.Edge), WidgetHostWindow.NormalizeEdge(target.Edge), StringComparison.Ordinal))
        {
            return false;
        }

        if (current.Settings.Count != target.Settings.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> pair in current.Settings)
        {
            if (!target.Settings.TryGetValue(pair.Key, out string? value) ||
                !string.Equals(value, pair.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Effective band thickness of the placement's edge, in DIPs.</summary>
    private static double ThicknessDip(Profile profile, WidgetPlacement placement, double scale)
    {
        int px = WidgetHostWindow.NormalizeEdge(placement.Edge) switch
        {
            "right" => profile.RightThickness,
            "bottom" => profile.BottomThickness,
            "left" => profile.LeftThickness,
            _ => profile.TopThickness,
        };
        return px / scale;
    }

    /// <summary>
    /// The widget's own band size across the edge in DIPs: thickness 脳 size factor when
    /// following thickness, else the fixed physical size. This is what the widget view
    /// receives as its ThicknessDip, so the coefficient actually scales the rendered widget.
    /// </summary>
    private static double BandDip(Profile profile, WidgetPlacement placement, double scale)
    {
        double thicknessDip = ThicknessDip(profile, placement, scale);
        return placement.FollowThickness
            ? thicknessDip * Math.Clamp(placement.SizeFactor, 0.1, 8.0)
            : Math.Max(1.0, placement.Size / scale);
    }

    private static WidgetEnvironment WithThickness(WidgetEnvironment baseEnvironment, double thicknessDip) => new()
    {
        ThicknessDip = thicknessDip,
        BorderColor = baseEnvironment.BorderColor,
        ForegroundColor = baseEnvironment.ForegroundColor,
    };

    /// <summary>Moves the host to the placement's rect, animating only when it actually changed.</summary>
    private void MoveTo(WidgetHostWindow host, Profile profile, WidgetPlacement placement, double scale, bool animate)
    {
        (int x, int y, int w, int h) = ComputeRect(profile, placement, scale);
        if (!host.SameRect(x, y, w, h))
        {
            host.SetRect(x, y, w, h, animate);
        }
    }

    /// <summary>
    /// Physical-pixel screen rect for one placement: band direction size follows the edge's
    /// effective thickness (脳 sizeFactor) or the placement's fixed physical size; along-edge size
    /// is band size 脳 the widget's preferred aspect; position is the normalized offset mapped into
    /// the span between the edge's corner radii, clamped to fit, centred inside the band.
    /// </summary>
    private (int X, int Y, int W, int H) ComputeRect(Profile profile, WidgetPlacement placement, double scale)
    {
        string edge = WidgetHostWindow.NormalizeEdge(placement.Edge);
        bool horizontal = edge is "top" or "bottom";

        double thicknessDip = ThicknessDip(profile, placement, scale);
        double bandDip = BandDip(profile, placement, scale);

        double aspect = 3.0;
        WidgetDescriptor? descriptor = WidgetRegistry.Find(placement.WidgetId);
        if (descriptor is not null && !double.IsNaN(descriptor.PreferredAspect) && descriptor.PreferredAspect > 0)
        {
            aspect = descriptor.PreferredAspect;
        }

        aspect = Math.Clamp(aspect, 0.5, 12.0);
        double alongDip = bandDip * aspect;

        double monitorWDip = _bounds.Width / scale;
        double monitorHDip = _bounds.Height / scale;
        double edgeLenDip = horizontal ? monitorWDip : monitorHDip;

        // Inset by the larger of the edge's two corner radii (DIP) so widgets stay off the corners.
        double cornerDip = edge switch
        {
            "top" => Math.Max(profile.EffectiveCornerRadiusTopLeft, profile.EffectiveCornerRadiusTopRight),
            "right" => Math.Max(profile.EffectiveCornerRadiusTopRight, profile.EffectiveCornerRadiusBottomRight),
            "bottom" => Math.Max(profile.EffectiveCornerRadiusBottomRight, profile.EffectiveCornerRadiusBottomLeft),
            _ => Math.Max(profile.EffectiveCornerRadiusBottomLeft, profile.EffectiveCornerRadiusTopLeft),
        } / scale;

        double inset = Math.Min(edgeLenDip / 2.0, Math.Max(0.0, cornerDip));
        double spanStart = inset;
        double spanEnd = edgeLenDip - inset;
        if (spanEnd - spanStart < 1.0)
        {
            spanStart = 0;
            spanEnd = edgeLenDip;
        }

        double center = spanStart + Math.Clamp(placement.Offset, 0.0, 1.0) * (spanEnd - spanStart);
        center = alongDip <= edgeLenDip
            ? Math.Clamp(center, alongDip / 2.0, edgeLenDip - alongDip / 2.0)
            : edgeLenDip / 2.0;

        // Cross-edge origin per anchor: borderInner centres the widget inside the band,
        // borderOuter starts just past the band toward the screen centre, screenInner starts
        // flush at the screen edge.
        double crossOriginDip = NormalizeAnchor(placement.Anchor) switch
        {
            "borderOuter" => edge switch
            {
                // Horizontal edges root the bars at the band's outer edge: the host rect ends
                // exactly on that line so the bar bottoms sit flush against it.
                "top" => Math.Max(0.0, thicknessDip - bandDip),
                "bottom" => monitorHDip - thicknessDip - bandDip,
                "left" => thicknessDip,
                _ => monitorWDip - thicknessDip - bandDip,
            },
            "screenInner" => edge switch
            {
                "top" => 0.0,
                "bottom" => monitorHDip - bandDip,
                "left" => 0.0,
                _ => monitorWDip - bandDip,
            },
            _ => edge switch
            {
                "top" => thicknessDip / 2.0 - bandDip / 2.0,
                "bottom" => monitorHDip - thicknessDip / 2.0 - bandDip / 2.0,
                "left" => thicknessDip / 2.0 - bandDip / 2.0,
                _ => monitorWDip - thicknessDip / 2.0 - bandDip / 2.0,
            },
        };

        double xDip = horizontal ? center - alongDip / 2.0 : crossOriginDip;
        double yDip = horizontal ? crossOriginDip : center - alongDip / 2.0;
        // Manual up/down nudge (DIP), positive = down, clamped to a sane range.
        yDip += Math.Clamp(placement.VOffset, -400.0, 400.0);
        double wDip = horizontal ? alongDip : bandDip;
        double hDip = horizontal ? bandDip : alongDip;

        int x = _bounds.Left + (int)Math.Round(xDip * scale);
        int y = _bounds.Top + (int)Math.Round(yDip * scale);
        int w = Math.Max(1, (int)Math.Round(wDip * scale));
        int h = Math.Max(1, (int)Math.Round(hDip * scale));
        return (x, y, w, h);
    }

    /// <summary>Normalizes the anchor string; unknown/blank values fall back to borderInner.</summary>
    private static string NormalizeAnchor(string? anchor) => anchor?.Trim().ToLowerInvariant() switch
    {
        "borderouter" => "borderOuter",
        "screeninner" => "screenInner",
        _ => "borderInner",
    };

    /// <summary>#RRGGBB / #AARRGGBB 鈫?Color; unparseable falls back to black.</summary>
    private static MediaColor ParseColor(string colorSpec)
    {
        try
        {
            return System.Windows.Media.ColorConverter.ConvertFromString(colorSpec) is MediaColor color ? color : System.Windows.Media.Colors.Black;
        }
        catch (FormatException)
        {
            return System.Windows.Media.Colors.Black;
        }
    }
}
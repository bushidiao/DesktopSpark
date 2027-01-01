// Material You scheme resolution for DesktopSpark: seed color -> tonal palettes ->
// M3 role colors. Port of the TONAL_SPOT / PHONE / contrast-level-0 path of
// material-color-utilities (ColorSpec2025 + DynamicScheme + DynamicColor foreground
// tone math), so the GUI follows the wallpaper exactly like Android's dynamic
// theming: key color feeds HCT palettes, roles are palette tones (primary C32/C26,
// secondary C16, tertiary rotated hue C28, neutral C5), and surfaces are the
// neutral palette ladder (dark N4/N6/N9/N12/N15, light N98/N96/N94/N92/N90).

namespace DesktopSpark.App;

/// <summary>Resolved M3 role colors (ARGB ints) for one seed + mode.</summary>
internal sealed class MaterialYouScheme
{
    public int Primary { get; private init; }
    public int OnPrimary { get; private init; }
    public int PrimaryContainer { get; private init; }
    public int OnPrimaryContainer { get; private init; }
    public int Surface { get; private init; }
    public int SurfaceDim { get; private init; }
    public int SurfaceBright { get; private init; }
    public int ScLowest { get; private init; }
    public int ScLow { get; private init; }
    public int ScContainer { get; private init; }
    public int ScHigh { get; private init; }
    public int ScHighest { get; private init; }
    public int OnSurface { get; private init; }
    public int OnSurfaceVariant { get; private init; }
    public int Outline { get; private init; }
    public int OutlineVariant { get; private init; }
    public int InverseSurface { get; private init; }
    public int InverseOnSurface { get; private init; }

    /// <summary>Key color for the secondary palette (MDIX CustomColorTheme secondary).</summary>
    public int SecondaryKey { get; private init; }

    public static MaterialYouScheme Create(int seedArgb, bool isDark)
    {
        McuHct source = McuHct.FromInt(seedArgb);
        double hue = source.Hue;

        // Palettes, ColorSpec2025 TONAL_SPOT / PHONE.
        McuTonalPalette primary = McuTonalPalette.FromHueAndChroma(hue, isDark ? 26 : 32);
        McuTonalPalette secondary = McuTonalPalette.FromHueAndChroma(hue, 16);
        McuTonalPalette tertiary = McuTonalPalette.FromHueAndChroma(
            RotateHue(source, [0, 20, 71, 161, 333, 360], [-40, 48, -32, 40, -32]), 28);
        McuTonalPalette neutral = McuTonalPalette.FromHueAndChroma(hue, 5);
        McuTonalPalette neutralVariant = McuTonalPalette.FromHueAndChroma(hue, 8.5);
        _ = tertiary; // role tones below use primary/neutral; tertiary kept for parity
        _ = neutralVariant;

        // Surface ladder, ColorSpec2025 (phone, non-yellow hues).
        double surfaceTone = isDark ? 4.0 : 98.0;
        double surfaceDimTone = isDark ? 4.0 : 87.0;
        double surfaceBrightTone = isDark ? 18.0 : 98.0;
        double scLowestTone = isDark ? 0.0 : 100.0;
        double scLowTone = isDark ? 6.0 : 96.0;
        double scContainerTone = isDark ? 9.0 : 94.0;
        double scHighTone = isDark ? 12.0 : 92.0;
        double scHighestTone = isDark ? 15.0 : 90.0;

        // Foreground roles resolve against surfaceBright (dark) / surfaceDim (light).
        double onBgTone = isDark ? surfaceBrightTone : surfaceDimTone;
        double onSurfaceTone = ForegroundTone(onBgTone, isDark ? 11.0 : 9.0);
        double onSurfaceVariantTone = ForegroundTone(onBgTone, isDark ? 6.0 : 4.5);
        double outlineTone = ForegroundTone(onBgTone, 3.0);
        double outlineVariantTone = ForegroundTone(onBgTone, 1.5);

        double inverseSurfaceTone = isDark ? 98.0 : 4.0;
        double inverseOnSurfaceTone = ForegroundTone(inverseSurfaceTone, 7.0);

        // Primary roles, ColorSpec2025 TONAL_SPOT.
        double primaryTone = isDark ? 80.0 : TMaxC(primary);
        primaryTone = AdjustForContrast(primaryTone, isDark ? surfaceBrightTone : surfaceDimTone, 4.5);
        double onPrimaryTone = ForegroundTone(primaryTone, 6.0);
        double primaryContainerTone = isDark
            ? TMinC(primary, 35, 93)
            : TMaxC(primary, 0, 90);
        double onPrimaryContainerTone = ForegroundTone(primaryContainerTone, 6.0);

        return new MaterialYouScheme
        {
            Primary = primary.Tone((int)Math.Round(primaryTone)),
            OnPrimary = primary.Tone((int)Math.Round(onPrimaryTone)),
            PrimaryContainer = primary.Tone((int)Math.Round(primaryContainerTone)),
            OnPrimaryContainer = primary.Tone((int)Math.Round(onPrimaryContainerTone)),
            Surface = neutral.Tone((int)Math.Round(surfaceTone)),
            SurfaceDim = neutral.Tone((int)Math.Round(surfaceDimTone)),
            SurfaceBright = neutral.Tone((int)Math.Round(surfaceBrightTone)),
            ScLowest = neutral.Tone((int)Math.Round(scLowestTone)),
            ScLow = neutral.Tone((int)Math.Round(scLowTone)),
            ScContainer = neutral.Tone((int)Math.Round(scContainerTone)),
            ScHigh = neutral.Tone((int)Math.Round(scHighTone)),
            ScHighest = neutral.Tone((int)Math.Round(scHighestTone)),
            OnSurface = neutral.Tone((int)Math.Round(onSurfaceTone)),
            OnSurfaceVariant = neutral.Tone((int)Math.Round(onSurfaceVariantTone)),
            Outline = neutral.Tone((int)Math.Round(outlineTone)),
            OutlineVariant = neutral.Tone((int)Math.Round(outlineVariantTone)),
            InverseSurface = neutral.Tone((int)Math.Round(inverseSurfaceTone)),
            InverseOnSurface = neutral.Tone((int)Math.Round(inverseOnSurfaceTone)),
            SecondaryKey = secondary.Tone(40),
        };
    }

    //////////////////////////////////////////////////////////////////
    // Ported helpers (DynamicScheme / ColorSpec2025 / DynamicColor) //
    //////////////////////////////////////////////////////////////////

    /// <summary>DynamicScheme.getRotatedHue piecewise hue rotation.</summary>
    private static double RotateHue(McuHct source, double[] breakpoints, double[] rotations)
    {
        double rotation = PiecewiseValue(source, breakpoints, rotations);
        return McuMath.SanitizeDegreesDouble(source.Hue + rotation);
    }

    private static double PiecewiseValue(McuHct source, double[] breakpoints, double[] values)
    {
        int size = Math.Min(breakpoints.Length - 1, values.Length);
        double sourceHue = source.Hue;
        for (int i = 0; i < size; i++)
        {
            if (sourceHue >= breakpoints[i] && sourceHue < breakpoints[i + 1])
            {
                return McuMath.SanitizeDegreesDouble(values[i]);
            }
        }

        return sourceHue;
    }

    /// <summary>ColorSpec2025 tMaxC: highest-chroma tone at or below the bound.</summary>
    private static double TMaxC(McuTonalPalette palette, double lowerBound = 0, double upperBound = 100) =>
        McuMath.ClampDouble(lowerBound, upperBound,
            FindBestToneForChroma(palette.Hue, palette.Chroma, 100, true));

    /// <summary>ColorSpec2025 tMinC: lowest-chroma tone at or above the bound.</summary>
    private static double TMinC(McuTonalPalette palette, double lowerBound, double upperBound) =>
        McuMath.ClampDouble(lowerBound, upperBound,
            FindBestToneForChroma(palette.Hue, palette.Chroma, 0, false));

    private static double FindBestToneForChroma(
        double hue, double chroma, double tone, bool byDecreasingTone)
    {
        double answer = tone;
        McuHct bestCandidate = McuHct.From(hue, chroma, answer);
        while (bestCandidate.Chroma < chroma)
        {
            if (tone < 0 || tone > 100)
            {
                break;
            }

            tone += byDecreasingTone ? -1.0 : 1.0;
            McuHct newCandidate = McuHct.From(hue, chroma, tone);
            if (bestCandidate.Chroma < newCandidate.Chroma)
            {
                bestCandidate = newCandidate;
                answer = tone;
            }
        }

        return answer;
    }

    /// <summary>ColorSpec2025.getTone contrast adjustment for a role with a background.</summary>
    private static double AdjustForContrast(double answer, double bgTone, double desiredRatio) =>
        McuContrast.RatioOfTones(bgTone, answer) >= desiredRatio
            ? answer
            : ForegroundTone(bgTone, desiredRatio);

    /// <summary>DynamicColor.foregroundTone.</summary>
    private static double ForegroundTone(double bgTone, double ratio)
    {
        double lighterTone = McuContrast.LighterUnsafe(bgTone, ratio);
        double darkerTone = McuContrast.DarkerUnsafe(bgTone, ratio);
        double lighterRatio = McuContrast.RatioOfTones(lighterTone, bgTone);
        double darkerRatio = McuContrast.RatioOfTones(darkerTone, bgTone);
        bool preferLighter = TonePrefersLightForeground(bgTone);
        if (preferLighter)
        {
            bool negligibleDifference = Math.Abs(lighterRatio - darkerRatio) < 0.1 &&
                lighterRatio < ratio && darkerRatio < ratio;
            return lighterRatio >= ratio || lighterRatio >= darkerRatio || negligibleDifference
                ? lighterTone
                : darkerTone;
        }

        return darkerRatio >= ratio || darkerRatio >= lighterRatio ? darkerTone : lighterTone;
    }

    private static bool TonePrefersLightForeground(double tone) => Math.Round(tone) < 60;
}
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Widgets.BasaltSpeed;

/// <summary>
/// Swaps a line of text character by character with an optional transition:
/// direct (instant) or blur (changed characters blur out, then the new text blurs in).
/// Characters that did not change stay perfectly still 閳?the effect never touches them.
/// </summary>
internal sealed class TextTransition
{
    public enum Mode
    {
        Direct,
        Blur,
    }

    private const double BlurPhaseMilliseconds = 260; // each phase: blur-out then blur-in
    private const double BlurPeakRadius = 8;

    private readonly Border _host; // fixed-height clip window for the character row
    private readonly StackPanel _row; // horizontal character cells
    private readonly Func<TextBlock> _charFactory;
    private readonly BlurEffect _blur = new() { Radius = 0 };
    private double _fontSize;
    private double _lineHeight;
    private Mode _mode = Mode.Direct;
    private string _text = "";
    private int _blurGeneration; // guards against a stale blur-out completion overwriting newer state

    public TextTransition(Func<TextBlock> charFactory, double fontSize)
    {
        _charFactory = charFactory;
        _fontSize = fontSize;
        _lineHeight = Math.Max(8.0, fontSize * 1.35);
        _row = new StackPanel { Orientation = Orientation.Horizontal };
        _host = new Border
        {
            ClipToBounds = true,
            Height = _lineHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = _row,
        };
    }

    public FrameworkElement Host => _host;

    public string CurrentText => _text;

    public void SetMode(Mode mode) => _mode = mode;

    /// <summary>Font size changed (band thickness): rebuild the static row at the new size.</summary>
    public void SetFontSize(double fontSize)
    {
        _fontSize = fontSize;
        _lineHeight = Math.Max(8.0, fontSize * 1.35);
        _host.Height = _lineHeight;
        RebuildStatic(_text);
    }

    /// <summary>Paints the initial line without any transition.</summary>
    public void SetInitial(string text) => RebuildStatic(text);

    /// <summary>Switches to newText; unchanged characters keep their current appearance.</summary>
    public void Change(string newText)
    {
        if (_text == newText)
        {
            return;
        }

        string oldText = _text;
        _text = newText;

        switch (_mode)
        {
            case Mode.Blur:
                StartBlur(oldText, newText);
                break;
            default:
                RebuildStatic(newText);
                break;
        }
    }

    private TextBlock MakeChar(char c)
    {
        var tb = _charFactory();
        tb.Text = c.ToString();
        tb.FontSize = _fontSize;
        tb.VerticalAlignment = VerticalAlignment.Center;
        return tb;
    }

    private void RebuildStatic(string text)
    {
        _row.Children.Clear();
        foreach (char c in text)
        {
            _row.Children.Add(MakeChar(c));
        }
    }

    /// <summary>
    /// Two-phase blur: changed characters of the old text blur out (radius 0 -> peak),
    /// then the row swaps to the new text and blurs in (peak -> 0). Unchanged characters
    /// never receive the effect. Length mismatch blurs the whole line as one cell.
    /// </summary>
    private void StartBlur(string oldText, string newText)
    {
        int generation = ++_blurGeneration;
        bool[]? changed = null;
        if (oldText.Length == newText.Length)
        {
            changed = new bool[newText.Length];
            for (int i = 0; i < newText.Length; i++)
            {
                changed[i] = oldText[i] != newText[i];
            }
        }

        BuildBlurRow(oldText, changed, radius: 0);
        RunBlurPhase(0, BlurPeakRadius, EasingMode.EaseIn, () =>
        {
            if (generation != _blurGeneration)
            {
                return; // a newer change superseded this blur-out
            }

            BuildBlurRow(newText, changed, radius: BlurPeakRadius);
            RunBlurPhase(BlurPeakRadius, 0, EasingMode.EaseOut, null);
        });
    }

    private void BuildBlurRow(string displayed, bool[]? changed, double radius)
    {
        _row.Children.Clear();
        _blur.Radius = radius; // base value before the animation takes over

        if (changed is null)
        {
            var whole = _charFactory();
            whole.Text = displayed;
            whole.FontSize = _fontSize;
            whole.VerticalAlignment = VerticalAlignment.Center;
            whole.Effect = _blur;
            _row.Children.Add(whole);
            return;
        }

        for (int i = 0; i < displayed.Length; i++)
        {
            TextBlock tb = MakeChar(displayed[i]);
            if (changed[i])
            {
                tb.Effect = _blur; // shared instance: one animation drives all changed chars
            }

            _row.Children.Add(tb);
        }
    }

    private void RunBlurPhase(double from, double to, EasingMode easing, Action? completed)
    {
        var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(BlurPhaseMilliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = easing },
        };
        if (completed is not null)
        {
            anim.Completed += (_, _) => completed();
        }

        _blur.BeginAnimation(BlurEffect.RadiusProperty, anim);
    }
}

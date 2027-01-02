using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Widgets.BasaltSpeed;

/// <summary>
/// Swaps a line of text character by character with an optional transition:
/// direct (instant), blur (changed characters blur out, then the new text blurs in),
/// scroll (only the changed characters roll vertically). Characters that did
/// not change stay perfectly still 鈥?the effect never touches them.
/// The host is a fixed-height clip window so rolls never shift the layout.
/// </summary>
internal sealed class TextTransition
{
    public enum Mode
    {
        Direct,
        Blur,
        Scroll,
    }

    private const double RollMilliseconds = 320;
    private const double BlurPhaseMilliseconds = 260; // each phase: blur-out then blur-in
    private const double BlurPeakRadius = 8;

    private readonly Border _host; // fixed-height clip window for the character row
    private readonly StackPanel _row; // horizontal character cells
    private readonly Func<TextBlock> _charFactory;
    private readonly BlurEffect _blur = new() { Radius = 0 };
    // Render priority: the settle rebuild must land inside the render pass that follows the
    // roll, otherwise the clear+re-add blinks as an empty frame between two paints.
    private readonly DispatcherTimer _settle = new(DispatcherPriority.Render, Dispatcher.CurrentDispatcher)
    {
        Interval = TimeSpan.FromMilliseconds(RollMilliseconds + 40),
    };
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
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            RebuildStatic(_text);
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
            case Mode.Scroll:
                StartScroll(oldText, newText);
                break;
            default:
                RebuildStatic(newText);
                break;
        }
    }

    private double CharWidth(char c)
    {
        TextBlock probe = MakeChar(c);
        probe.Measure(new Size(double.PositiveInfinity, _lineHeight));
        return Math.Max(1.0, probe.DesiredSize.Width);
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

    private void StartScroll(string oldText, string newText)
    {
        _row.Children.Clear();

        if (oldText.Length != newText.Length)
        {
            // Length changed: whole-line roll (old out upward, new in from below).
            var stack = NewRollStack(oldText, newText);
            _row.Children.Add(stack);
            AnimateRoll(stack);
            _settle.Stop();
            _settle.Start();
            return;
        }

        bool anyChanged = false;
        for (int i = 0; i < newText.Length; i++)
        {
            if (oldText[i] == newText[i])
            {
                _row.Children.Add(MakeChar(newText[i])); // unchanged: perfectly still
                continue;
            }

            anyChanged = true;
            double width = Math.Max(CharWidth(oldText[i]), CharWidth(newText[i]));
            var cell = new Border
            {
                Width = width,
                Height = _lineHeight,
                ClipToBounds = true,
                Child = NewRollStack(oldText[i].ToString(), newText[i].ToString()),
            };
            _row.Children.Add(cell);
        }

        if (!anyChanged)
        {
            return;
        }

        foreach (var child in _row.Children)
        {
            if (child is Border { Child: StackPanel stack })
            {
                AnimateRoll(stack);
            }
        }

        _settle.Stop();
        _settle.Start();
    }

    private StackPanel NewRollStack(string topText, string bottomText)
    {
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        foreach (string part in new[] { topText, bottomText })
        {
            var tb = _charFactory();
            tb.Text = part;
            tb.FontSize = _fontSize;
            tb.Height = _lineHeight;
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(tb);
        }

        return stack;
    }

    private void AnimateRoll(StackPanel stack)
    {
        var transform = new TranslateTransform();
        stack.RenderTransform = transform;
        // Linear: steady constant-speed roll so the incoming character visibly travels
        // the whole clip window (ease-out front-loads it into a pop-in).
        var anim = new DoubleAnimation(0, -_lineHeight, TimeSpan.FromMilliseconds(RollMilliseconds));
        transform.BeginAnimation(TranslateTransform.YProperty, anim);
    }
}
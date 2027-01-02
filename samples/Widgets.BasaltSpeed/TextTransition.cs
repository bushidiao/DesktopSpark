using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Widgets.BasaltSpeed;

/// <summary>
/// Swaps one line of text with an optional transition:
/// direct (instant swap), blur (Gaussian blur sharpens in), scroll (vertical roll).
/// The host is a fixed-height clip window, so the roll never shifts the layout.
/// </summary>
internal sealed class TextTransition
{
    public enum Mode
    {
        Direct,
        Blur,
        Scroll,
    }

    private readonly Border _host;
    private readonly StackPanel _stack;
    private readonly TranslateTransform _transform;
    private readonly Func<TextBlock> _lineFactory;
    private TextBlock _current;
    private Mode _mode = Mode.Direct;
    private bool _scrolling;
    private BlurEffect? _blur;

    public TextTransition(Func<TextBlock> lineFactory, double lineHeight)
    {
        _lineFactory = lineFactory;
        _transform = new TranslateTransform();
        _stack = new StackPanel { RenderTransform = _transform };
        _host = new Border
        {
            ClipToBounds = true,
            Height = lineHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = _stack,
        };
    }

    public FrameworkElement Host => _host;

    /// <summary>The text block currently displayed (font size may be updated by the owner).</summary>
    public TextBlock Current => _current;

    public string CurrentText => _current?.Text ?? "";

    public void SetMode(Mode mode) => _mode = mode;

    public void SetLineHeight(double lineHeight)
    {
        _host.Height = lineHeight;
        foreach (var child in _stack.Children)
        {
            if (child is TextBlock tb)
            {
                tb.Height = lineHeight;
            }
        }
    }

    /// <summary>Paints the initial line without any transition.</summary>
    public void SetInitial(TextBlock first)
    {
        first.Height = _host.Height;
        _stack.Children.Add(first);
        _current = first;
    }

    /// <summary>Switches to newText using the configured transition; no-op when unchanged.</summary>
    public void Change(string newText)
    {
        if (_current is null || _current.Text == newText)
        {
            return;
        }

        switch (_mode)
        {
            case Mode.Blur:
                _current.Text = newText;
                StartBlur();
                break;
            case Mode.Scroll:
                StartScroll(newText);
                break;
            default:
                _current.Text = newText;
                break;
        }
    }

    private void StartBlur()
    {
        _blur ??= new BlurEffect { Radius = 7 };
        _current.Effect = _blur;
        var anim = new DoubleAnimation(7, 0, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        _blur.BeginAnimation(BlurEffect.RadiusProperty, anim);
    }

    private void StartScroll(string newText)
    {
        if (_scrolling)
        {
            // Finish an in-flight roll instantly before starting a new one.
            _stack.Children.Clear();
            _stack.Children.Add(_current);
            _transform.BeginAnimation(TranslateTransform.YProperty, null);
            _transform.Y = 0;
            _scrolling = false;
        }

        var incoming = _lineFactory();
        incoming.Text = newText;
        incoming.Height = _host.Height;
        _stack.Children.Add(incoming);

        double height = _host.Height;
        var anim = new DoubleAnimation(0, -height, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        _scrolling = true;
        anim.Completed += (_, _) =>
        {
            _stack.Children.Clear();
            _stack.Children.Add(incoming);
            _transform.BeginAnimation(TranslateTransform.YProperty, null);
            _transform.Y = 0;
            _current = incoming;
            _scrolling = false;
        };
        _transform.BeginAnimation(TranslateTransform.YProperty, anim);
    }
}
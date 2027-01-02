using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace DesktopSpark.App;

/// <summary>
/// Fade-in on showing and fade-out on closing for the dialog windows: opening animates
/// opacity 0→1, closing cancels the event, animates 1→0 and closes on completion.
/// </summary>
public static class WindowFade
{
    private const double InMs = 160;
    private const double OutMs = 140;

    public static void Attach(Window win)
    {
        // Start invisible; the Loaded fade-in runs right after the window becomes visible.
        win.Opacity = 0;
        win.Loaded += (_, _) =>
        {
            var inAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(InMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            };
            win.BeginAnimation(Window.OpacityProperty, inAnim);
        };

        win.Closing += (_, e) =>
        {
            // First close request cancels, fades out, then really closes on completion.
            if (win.Tag is bool closing && closing)
            {
                return;
            }

            win.Tag = true;
            e.Cancel = true;
            var outAnim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(OutMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
            };
            outAnim.Completed += (_, _) => win.Close();
            win.BeginAnimation(Window.OpacityProperty, outAnim);
        };
    }
}
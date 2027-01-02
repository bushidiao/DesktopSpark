using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DesktopSpark.Widgets;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
// WinForms is enabled project-wide (implicit System.Drawing/Forms usings collide with WPF
// names); pin the WPF variants explicitly.
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Colors = System.Windows.Media.Colors;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace DesktopSpark.App;

/// <summary>
/// Standalone popup editor for one widget placement: every setting lives in its own labeled
/// row (name on the left, control on the right) instead of the unlabeled inline stack. 保存
/// writes the whole form into the placement and live-applies; 关闭 discards.
/// </summary>
public partial class SettingsWindow
{
    /// <summary>Opens the widget settings popup for one placement of the displayed list.</summary>
    private void OpenWidgetSettingsPopup(Profile source, int index, bool readOnly)
    {
        try
        {
            OpenWidgetSettingsPopupCore(source, index, readOnly);
        }
        catch (Exception ex)
        {
            System.IO.File.AppendAllText(@"C:\Users\u\AppData\Local\Temp\opencode\popup_debug.log",
                DateTime.Now.ToString("HH:mm:ss") + " popup exception: " + ex + "\n" + ex.StackTrace + "\n----\n");
            throw;
        }
    }

    private void OpenWidgetSettingsPopupCore(Profile source, int index, bool readOnly)
    {
        if (index < 0 || index >= source.Widgets.Count)
        {
            return;
        }

        WidgetPlacement placement = source.Widgets[index];
        WidgetDescriptor? descriptor = WidgetRegistry.Find(placement.WidgetId);

        Window win = new()
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            Topmost = true,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
            UseLayoutRounding = true,
        };
        win.Resources = Resources; // share the main dialog's M3 roles / styles (incl. dynamic wallpaper scheme)

        System.Windows.Media.Brush shellBg = TryFindResource("M3.SC.High") as System.Windows.Media.Brush ?? Brushes.White;
        System.Windows.Media.Brush onSurface = TryFindResource("M3.OnSurface") as System.Windows.Media.Brush ?? Brushes.Black;

        Border shell = new()
        {
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(28),
            Background = shellBg,
        };
        shell.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 18,
            ShadowDepth = 3,
            Direction = 270,
            Color = Colors.Black,
            Opacity = 0.28,
        };

        Grid root = new() { Margin = new Thickness(24, 16, 24, 24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // scroll body
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer

        // Header: title + widget name + round close button.
        Grid header = new() { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        StackPanel headerText = new() { Orientation = Orientation.Vertical };
        headerText.Children.Add(new TextBlock
        {
            Text = Lang.T("小组件设置", "Widget settings"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = onSurface,
        });
        string widgetName = descriptor?.DisplayName ?? placement.WidgetId;
        headerText.Children.Add(new TextBlock
        {
            Text = widgetName,
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 0),
            Foreground = TryFindResource("M3.OnSurfaceVariant") as System.Windows.Media.Brush ?? onSurface,
        });
        Grid.SetColumn(headerText, 0);
        header.Children.Add(headerText);

        Button closeButton = new()
        {
            Style = (Style)FindResource("M3EIconRound"),
            Padding = new Thickness(0),
            ToolTip = Lang.T("关闭", "Close"),
            Content = new PackIcon { Kind = PackIconKind.Close, Width = 20, Height = 20 },
        };
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // Body: labeled rows inside a scroll viewer.
        ScrollViewer scroll = new()
        {
            MaxHeight = 560,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        StackPanel body = new();
        scroll.Content = body;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        // Placement rows: text fields carry their name as the native outlined floating hint
        // (no separate left column); switches/combos keep the left name label.
        TextBox offsetBox = CreateWidgetTextBox(Lang.T("位置 %", "Position %"));
        offsetBox.Text = (placement.Offset * 100).ToString(CultureInfo.InvariantCulture);
        body.Children.Add(offsetBox);

        CheckBox followBox = new() { IsEnabled = !readOnly, VerticalAlignment = VerticalAlignment.Center };
        if (onSurface is System.Windows.Media.Brush b1)
        {
            followBox.Foreground = b1;
        }

        followBox.IsChecked = placement.FollowThickness;
        body.Children.Add(MakeLabeledRow(Lang.T("随厚度", "Follow thickness"), followBox, onSurface));

        TextBox sizeBox = CreateWidgetTextBox(placement.FollowThickness
            ? Lang.T("尺寸系数", "Size factor")
            : Lang.T("尺寸 px", "Size px"));
        sizeBox.Text = (placement.FollowThickness ? placement.SizeFactor : placement.Size).ToString(CultureInfo.InvariantCulture);
        body.Children.Add(sizeBox);

        // Declared settings: combos/switches get a left name label, text fields the native hint.
        List<(WidgetSetting Setting, FrameworkElement Control)> settingRows = new();
        if (descriptor?.Settings is { Count: > 0 } settings)
        {
            foreach (WidgetSetting setting in settings)
            {
                string current = setting.DefaultValue;
                if (placement.Settings is not null &&
                    placement.Settings.TryGetValue(setting.Key, out string? saved) &&
                    !string.IsNullOrWhiteSpace(saved))
                {
                    current = saved;
                }

                FrameworkElement control = BuildPopupSettingControl(setting, current, !readOnly, onSurface);
                settingRows.Add((setting, control));
                if (control is TextBox textBox)
                {
                    body.Children.Add(textBox);
                }
                else
                {
                    body.Children.Add(MakeLabeledRow(setting.Label, control, onSurface));
                }
            }
        }

        // Footer: discard + save capsules, right aligned.
        Grid footer = new() { Margin = new Thickness(0, 16, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        StackPanel footerButtons = new() { Orientation = Orientation.Horizontal };
        Button saveButton = new()
        {
            Style = (Style)FindResource("M3EPillFilled"),
            Content = Lang.T("保存", "Save"),
            IsEnabled = !readOnly,
        };
        Button cancelButton = new()
        {
            Style = (Style)FindResource("M3EPillFlat"),
            Content = Lang.T("关闭", "Close"),
        };
        footerButtons.Children.Add(cancelButton);
        footerButtons.Children.Add(new Border { Width = 8 });
        footerButtons.Children.Add(saveButton);
        Grid.SetColumn(footerButtons, 3);
        footer.Children.Add(footerButtons);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        shell.Child = root;
        win.Content = shell;

        closeButton.Click += (_, _) => win.Close();
        cancelButton.Click += (_, _) => win.Close();
        saveButton.Click += (_, _) =>
        {
            // Write the whole form into the placement (still bound by reference), then apply.
            if (index < source.Widgets.Count && ReferenceEquals(source.Widgets[index], placement))
            {
                if (double.TryParse(offsetBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double pct))
                {
                    placement.Offset = Math.Clamp(pct, 0, 100) / 100.0;
                }

                placement.FollowThickness = followBox.IsChecked == true;
                if (double.TryParse(sizeBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double sizeValue))
                {
                    if (placement.FollowThickness)
                    {
                        placement.SizeFactor = Math.Clamp(sizeValue, 0.1, 8);
                    }
                    else
                    {
                        placement.Size = Math.Clamp(sizeValue, 4, 2000);
                    }
                }

                foreach ((WidgetSetting setting, FrameworkElement control) in settingRows)
                {
                    string value = ReadPopupSettingValue(setting, control);
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        placement.Settings?.Remove(setting.Key);
                    }
                    else
                    {
                        placement.Settings ??= new Dictionary<string, string>();
                        placement.Settings[setting.Key] = value;
                    }
                }
            }

            LiveApply();
            RebuildWidgetRows();
            win.Close();
        };

        win.Show();
    }

    /// <summary>One labeled row: name on the left (M3 label weight), control filling the rest.</summary>
    private Grid MakeLabeledRow(string label, FrameworkElement control, System.Windows.Media.Brush onSurface)
    {
        Grid row = new() { Margin = new Thickness(0, 10, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        TextBlock name = new()
        {
            Text = label,
            FontSize = 14,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = onSurface,
        };
        Grid.SetColumn(name, 0);
        row.Children.Add(name);
        control.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);

        return row;
    }

    /// <summary>Right-hand control for a declared setting inside the popup.</summary>
    private FrameworkElement BuildPopupSettingControl(WidgetSetting setting, string current, bool enabled, System.Windows.Media.Brush onSurface)
    {
        switch (setting.Kind)
        {
            case WidgetSettingKind.Boolean:
            {
                CheckBox box = new() { IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center };
                box.IsChecked = string.Equals(current, "true", StringComparison.OrdinalIgnoreCase) || current == "1";
                return box;
            }

            case WidgetSettingKind.Choice when setting.Choices.Count > 0:
            {
                ComboBox combo = new()
                {
                    Style = (Style)FindResource("MaterialDesignComboBox"),
                    FontSize = 14,
                    IsEnabled = enabled,
                    VerticalAlignment = VerticalAlignment.Center,
                    ItemsSource = setting.Choices,
                };
                combo.SelectedItem = setting.Choices.Contains(current)
                    ? current
                    : setting.Choices.Contains(setting.DefaultValue) ? setting.DefaultValue : null;
                return combo;
            }

            default: // Text / Integer: native outlined style, name as floating hint
            {
                TextBox box = CreateWidgetTextBox(setting.Label);
                box.Text = current;
                box.IsEnabled = enabled;
                return box;
            }
        }
    }

    /// <summary>Reads one popup control's value back as the settings-map string.</summary>
    private string ReadPopupSettingValue(WidgetSetting setting, FrameworkElement control)
    {
        switch (setting.Kind)
        {
            case WidgetSettingKind.Boolean:
                return control is CheckBox cb && cb.IsChecked == true ? "true" : "false";
            case WidgetSettingKind.Choice when control is ComboBox combo:
                return combo.SelectedItem as string ?? string.Empty;
            default:
                return control is TextBox tb ? tb.Text.Trim() : string.Empty;
        }
    }
}
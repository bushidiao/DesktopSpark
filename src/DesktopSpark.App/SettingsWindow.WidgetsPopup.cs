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
            System.Diagnostics.Debug.WriteLine("Widget popup exception: " + ex);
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

        // MDIX TextBox templates fall back to Black when no ancestor supplies TextElement.Foreground,
        // so the popup window must carry the resolved on-surface role itself (dark scheme otherwise
        // paints field values and floating hints black on the dark shell).
        win.Foreground = onSurface;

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

        Grid root = new() { Margin = new Thickness(24, 12, 24, 24) }; // main dialog's grid margin
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // scroll body
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer

        // Header: title + widget name + round close button. Row 0 is a fixed 40px band so the
        // headline's vertical center and the close button's center land on the same line; the
        // small top inset keeps the band near the shell top.
        // Top inset 12 puts the header band at shell+24, matching the shell's 24px right inset
        // so the close button's top and right margins are identical.
        Grid header = new() { Margin = new Thickness(0, 8, 0, 2) };
        header.MouseLeftButtonDown += (_, e) =>
        {
            // Ignore drags started on the close button so it stays clickable.
            if (e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase)
            {
                return;
            }

            win.DragMove();
        };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) }); // title + close band
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });     // subtitle

        Grid headerText = new();
        headerText.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        headerText.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Same heading style as the main dialog's title bar for visual parity.
        TextBlock titleText = new()
        {
            Text = Lang.T("小组件设置", "Widget settings"),
            Style = (Style)FindResource("MaterialDesignHeadline5TextBlock"),
            Foreground = onSurface, // MDIX headline style doesn't pick up the dynamic role override
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetRow(titleText, 0);
        headerText.Children.Add(titleText);
        string widgetName = descriptor?.DisplayName ?? placement.WidgetId;
        TextBlock subtitleText = new()
        {
            Text = widgetName,
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 12), // main dialog's MonitorText bottom margin
            Foreground = TryFindResource("M3.OnSurfaceVariant") as System.Windows.Media.Brush ?? onSurface,
        };
        Grid.SetRow(subtitleText, 1);
        headerText.Children.Add(subtitleText);
        Grid.SetColumn(headerText, 0);
        Grid.SetRowSpan(headerText, 2); // span both header rows so the subtitle row keeps its height
        header.Children.Add(headerText);

        Button closeButton = new()
        {
            Style = (Style)FindResource("M3EIconRound"),
            Padding = new Thickness(0),
            ToolTip = Lang.T("关闭", "Close"),
            Content = new PackIcon { Kind = PackIconKind.Close, Width = 20, Height = 20 },
            VerticalAlignment = VerticalAlignment.Top, // top margin equals the shell's right inset
        };
        Grid.SetColumn(closeButton, 1);
        Grid.SetRow(closeButton, 0);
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
        // Bottom breathing room so the last combo's underline isn't clipped by the viewport.
        StackPanel body = new() { Margin = new Thickness(0, 0, 0, 8) };
        scroll.Content = body;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        // Placement rows: text fields carry their name as the native outlined floating hint
        // (no separate left column); switches/combos keep the left name label.
        TextBox offsetBox = CreateWidgetTextBox(Lang.T("位置 %", "Position %"));
        offsetBox.Text = (placement.Offset * 100).ToString(CultureInfo.InvariantCulture);
        body.Children.Add(offsetBox);

        TextBox vOffsetBox = CreateWidgetTextBox(Lang.T("上下偏移(px)", "Vertical offset (px)"));
        vOffsetBox.Text = placement.VOffset.ToString(CultureInfo.InvariantCulture);
        body.Children.Add(vOffsetBox);

        // Cross-edge anchor: where along the thickness axis the widget sits relative to the band.
        ComboBox anchorCombo = new()
        {
            Style = (Style)FindResource("MaterialDesignComboBox"),
            IsEnabled = !readOnly,
        };
        anchorCombo.Items.Add(Lang.T("边框内侧", "Border inner"));
        anchorCombo.Items.Add(Lang.T("边框外侧", "Border outer"));
        anchorCombo.SelectedIndex = placement.Anchor?.Trim().ToLowerInvariant() == "borderouter" ? 1 : 0;
        body.Children.Add(MakeLabeledRow(Lang.T("贴边锚点", "Edge anchor"), anchorCombo, onSurface));

        void ApplyAnchor()
        {
            placement.Anchor = anchorCombo.SelectedIndex == 1 ? "borderOuter" : "borderInner";
        }

        anchorCombo.SelectionChanged += (_, _) =>
        {
            if (readOnly)
            {
                return;
            }

            ApplyAnchor();
            LiveApply();
        };

        CheckBox followBox = new() { IsEnabled = !readOnly, VerticalAlignment = VerticalAlignment.Center };
        if (onSurface is System.Windows.Media.Brush b1)
        {
            followBox.Foreground = b1;
        }

        // Intuitive convention: checked = size follows edge thickness (thickness × factor),
        // unchecked = fixed px size.
        followBox.IsChecked = placement.FollowThickness;
        body.Children.Add(MakeLabeledRow(Lang.T("随厚度", "Follow thickness"), followBox, onSurface));

        // Checked shows the thickness factor; unchecked shows the physical px size.
        TextBox sizeBox = CreateWidgetTextBox(placement.FollowThickness
            ? Lang.T("尺寸系数", "Size factor")
            : Lang.T("尺寸 px", "Size px"));
        sizeBox.Text = (placement.FollowThickness ? placement.SizeFactor : placement.Size).ToString(CultureInfo.InvariantCulture);
        body.Children.Add(sizeBox);

        // Live apply: every control writes straight into the placement and refreshes the
        // overlays on change, exactly like the inline editors used to (保存 only confirms).
        void WriteSetting(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                placement.Settings?.Remove(key);
            }
            else
            {
                placement.Settings ??= new Dictionary<string, string>();
                placement.Settings[key] = value;
            }

            LiveApply();
        }

        void UpdateSizeMeaning()
        {
            HintAssist.SetHint(sizeBox, placement.FollowThickness
                ? Lang.T("尺寸系数", "Size factor")
                : Lang.T("尺寸 px", "Size px"));
            sizeBox.Text = (placement.FollowThickness ? placement.SizeFactor : placement.Size).ToString(CultureInfo.InvariantCulture);
        }

        offsetBox.TextChanged += (_, _) =>
        {
            if (readOnly)
            {
                return;
            }

            if (double.TryParse(offsetBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double pct))
            {
                placement.Offset = Math.Clamp(pct, 0, 100) / 100.0;
                LiveApply();
            }
        };

        vOffsetBox.TextChanged += (_, _) =>
        {
            if (readOnly)
            {
                return;
            }

            if (double.TryParse(vOffsetBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double voff))
            {
                placement.VOffset = Math.Clamp(voff, -400, 400);
                LiveApply();
            }
        };

        followBox.Checked += (_, _) =>
        {
            if (readOnly)
            {
                return;
            }

            placement.FollowThickness = true; // checked = thickness × factor
            UpdateSizeMeaning();
            LiveApply();
        };
        followBox.Unchecked += (_, _) =>
        {
            if (readOnly)
            {
                return;
            }

            placement.FollowThickness = false; // unchecked = fixed px size
            UpdateSizeMeaning();
            LiveApply();
        };

        sizeBox.TextChanged += (_, _) =>
        {
            if (readOnly)
            {
                return;
            }

            if (!double.TryParse(sizeBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double sizeValue))
            {
                return; // unparseable/empty text leaves the model untouched
            }

            if (placement.FollowThickness) // checkbox checked = factor field
            {
                placement.SizeFactor = Math.Clamp(sizeValue, 0.1, 8);
            }
            else
            {
                placement.Size = Math.Clamp(sizeValue, 4, 2000);
            }

            LiveApply();
        };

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
                if (control is CheckBox settingBox)
                {
                    settingBox.Checked += (_, _) => WriteSetting(setting.Key, "true");
                    settingBox.Unchecked += (_, _) => WriteSetting(setting.Key, "false");
                    body.Children.Add(MakeLabeledRow(setting.Label, settingBox, onSurface));
                }
                else if (control is ComboBox settingCombo)
                {
                    settingCombo.SelectionChanged += (_, _) =>
                    {
                        if (settingCombo.SelectedItem is string value)
                        {
                            WriteSetting(setting.Key, value);
                        }
                    };
                    body.Children.Add(MakeLabeledRow(setting.Label, settingCombo, onSurface));
                }
                else if (control is TextBox settingTextBox)
                {
                    settingTextBox.TextChanged += (_, _) =>
                    {
                        string text = settingTextBox.Text.Trim();
                        if (setting.Kind == WidgetSettingKind.Integer)
                        {
                            if (int.TryParse(text, out int intValue))
                            {
                                WriteSetting(setting.Key, intValue.ToString(CultureInfo.InvariantCulture));
                            }

                            return; // unparseable integers never reach the model
                        }

                        WriteSetting(setting.Key, text);
                    };
                    body.Children.Add(settingTextBox);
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
        Button syncButton = new()
        {
            Style = (Style)FindResource("M3EPillFlat"),
            Content = Lang.T("同步到所有", "Sync to all"),
            ToolTip = Lang.T(
                "把本组件的摆放与全部设置项同步到所有计划(默认/桌面/各应用)中的同名组件, 各自保留所在边; 一次更改应用到全部",
                "Copy this widget's placement and every setting to the same-named widgets in all plans (default/desktop/each app); each keeps its own edge"),
            IsEnabled = !readOnly,
        };
        footerButtons.Children.Add(cancelButton);
        footerButtons.Children.Add(new Border { Width = 8 });
        footerButtons.Children.Add(syncButton);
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
        syncButton.Click += (_, _) =>
        {
            SyncPlacementToSameName(source, index);
            LiveApply();
            RebuildWidgetRows();
            try
            {
                Settings.Save(FrameSettings.ConfigPath);
            }
            catch (Exception)
            {
                // overlays already refreshed; persistence failure is non-fatal here
            }

            ShowSnackbar(Lang.T("已同步同名组件", "Synced same-name widgets"));
        };
        saveButton.Click += (_, _) =>
        {
            // Write the whole form into the placement (still bound by reference), then apply.
            if (index < source.Widgets.Count && ReferenceEquals(source.Widgets[index], placement))
            {
                if (double.TryParse(offsetBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double pct))
                {
                    placement.Offset = Math.Clamp(pct, 0, 100) / 100.0;
                }

                if (double.TryParse(vOffsetBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double voff))
                {
                    placement.VOffset = Math.Clamp(voff, -400, 400);
                }

                ApplyAnchor();
                placement.FollowThickness = followBox.IsChecked == true; // checked = factor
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

        WindowFade.Attach(win);
        win.Show();
    }

    /// <summary>
    /// Copies the placement's placement fields and every declared setting to all same-named
    /// placements across every plan (default / desktop / each app); each target keeps its own
    /// edge. Backs the popup's 同步同名 button: one change applied everywhere.
    /// </summary>
    private void SyncPlacementToSameName(Profile source, int index)
    {
        if (index < 0 || index >= source.Widgets.Count)
        {
            return;
        }

        WidgetPlacement src = source.Widgets[index];
        string id = (src.WidgetId ?? string.Empty).Trim();
        if (id.Length == 0)
        {
            return;
        }

        List<Profile> plans = new() { Settings.DefaultProfile };
        if (Settings.DesktopProfile is not null)
        {
            plans.Add(Settings.DesktopProfile);
        }

        foreach (Profile app in Settings.AppProfiles.Values)
        {
            plans.Add(app);
        }

        foreach (Profile plan in plans)
        {
            foreach (WidgetPlacement target in plan.Widgets ?? new List<WidgetPlacement>())
            {
                if (!string.Equals((target.WidgetId ?? string.Empty).Trim(), id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                target.Offset = src.Offset;
                target.VOffset = src.VOffset;
                target.Anchor = src.Anchor;
                target.FollowThickness = src.FollowThickness;
                target.SizeFactor = src.SizeFactor;
                target.Size = src.Size;
                target.Settings = new Dictionary<string, string>(src.Settings, StringComparer.OrdinalIgnoreCase);
            }
        }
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
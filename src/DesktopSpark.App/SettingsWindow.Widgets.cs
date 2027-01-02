using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopSpark.Widgets;
using MaterialDesignThemes.Wpf;

namespace DesktopSpark.App;

/// <summary>
/// Widget-placement editing for the settings dialog: one compact editor block per
/// <see cref="WidgetPlacement"/> (widget/edge selectors + size row + the widget's declared
/// settings), generated into <c>WidgetRowsPanel</c>. Edits write straight into the displayed
/// profile's model and refresh the overlays via <see cref="SettingsWindow.LiveApply"/>.
/// </summary>
public partial class SettingsWindow
{
    /// <summary>One widget-selector entry: placement widget id + display text.</summary>
    private sealed class WidgetOption
    {
        public WidgetOption(string id, string text)
        {
            Id = id;
            Text = text;
        }

        public string Id { get; }
        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>One edge-selector entry: the stored edge value ("top"/...) + localized label.</summary>
    private sealed class EdgeOption
    {
        public EdgeOption(string value, string text)
        {
            Value = value;
            Text = text;
        }

        public string Value { get; }
        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>What the widget rows currently display: source profile slot key + read-only state,
    /// so UpdateFollowUi only rebuilds when they actually change.</summary>
    private string _widgetRowsSourceKey = "\0";
    private bool _widgetRowsReadOnly;

    /// <summary>True while RebuildWidgetRows fills the rows programmatically: event handlers
    /// ignore the resulting TextChanged/SelectionChanged fires (the model already holds the values).</summary>
    private bool _widgetRowsRebuilding;

    /// <summary>
    /// Rebuilds the widget rows for the list currently displayed: the selected profile's own
    /// <c>Widgets</c>, or the default profile's list when the follow checkbox is unchecked
    /// (read-only then). Every programmatic fill runs under <c>_suppressLiveApply</c> so no
    /// half-built state reaches the model. Never calls UpdateFollowUi (that would recurse).
    /// </summary>
    private void RebuildWidgetRows()
    {
        bool isDefault = string.Equals(_selectedProfileKey, "default", StringComparison.OrdinalIgnoreCase);
        bool followWidgets = !isDefault && WidgetsFollowBox.IsChecked != true;
        Profile source = followWidgets ? Settings.DefaultProfile : GetSelectedProfile();
        bool readOnly = followWidgets;

        _widgetRowsSourceKey = followWidgets ? "default" : _selectedProfileKey;
        _widgetRowsReadOnly = readOnly;

        _widgetRowsRebuilding = true;
        _suppressLiveApply = true;
        try
        {
            WidgetRowsPanel.Children.Clear();
            List<WidgetPlacement> widgets = source.Widgets ?? new List<WidgetPlacement>();
            for (int i = 0; i < widgets.Count; i++)
            {
                WidgetRowsPanel.Children.Add(BuildWidgetRow(i, source, readOnly));
            }
        }
        finally
        {
            _suppressLiveApply = false;
            _widgetRowsRebuilding = false;
        }
    }

    /// <summary>Builds one placement's editor block; index locates the placement inside the displayed list.</summary>
    private UIElement BuildWidgetRow(int index, Profile source, bool readOnly)
    {
        WidgetPlacement placement = source.Widgets[index];
        StackPanel block = new() { Margin = new Thickness(0, 0, 0, 12) };

        // Row 1: widget selector + edge selector + round remove button.
        Grid row1 = new() { Margin = new Thickness(0, 4, 0, 0) };
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        System.Windows.Controls.ComboBox widgetCombo = new()
        {
            Style = (Style)FindResource("MaterialDesignComboBox"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = !readOnly,
        };
        List<WidgetOption> widgetOptions = new();
        foreach (WidgetDescriptor widget in WidgetRegistry.Widgets)
        {
            widgetOptions.Add(new WidgetOption(widget.Id, widget.DisplayName));
        }

        WidgetDescriptor? descriptor = WidgetRegistry.Find(placement.WidgetId);
        if (descriptor is null && !string.IsNullOrWhiteSpace(placement.WidgetId))
        {
            widgetOptions.Add(new WidgetOption(placement.WidgetId.Trim(),
                Lang.T("未知组件: ", "Unknown widget: ") + placement.WidgetId));
        }

        widgetCombo.ItemsSource = widgetOptions;
        widgetCombo.SelectedItem = widgetOptions.FirstOrDefault(o =>
            string.Equals(o.Id, placement.WidgetId, StringComparison.OrdinalIgnoreCase));
        widgetCombo.SelectionChanged += (_, _) =>
        {
            if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            if (widgetCombo.SelectedItem is WidgetOption option)
            {
                source.Widgets[index].WidgetId = option.Id;
            }

            RebuildWidgetRows(); // the declared settings depend on the picked widget
            LiveApply();
        };
        Grid.SetColumn(widgetCombo, 0);

        System.Windows.Controls.ComboBox edgeCombo = new()
        {
            Style = (Style)FindResource("MaterialDesignComboBox"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = !readOnly,
        };
        List<EdgeOption> edgeOptions = new()
        {
            new EdgeOption("top", Lang.T("上", "Top")),
            new EdgeOption("right", Lang.T("右", "Right")),
            new EdgeOption("bottom", Lang.T("下", "Bottom")),
            new EdgeOption("left", Lang.T("左", "Left")),
        };
        edgeCombo.ItemsSource = edgeOptions;
        edgeCombo.SelectedItem = edgeOptions.FirstOrDefault(e =>
            string.Equals(e.Value, placement.Edge, StringComparison.OrdinalIgnoreCase));
        edgeCombo.SelectionChanged += (_, _) =>
        {
            if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            if (edgeCombo.SelectedItem is EdgeOption option)
            {
                source.Widgets[index].Edge = option.Value;
            }

            LiveApply();
        };
        Grid.SetColumn(edgeCombo, 2);

        System.Windows.Controls.Button removeButton = new()
        {
            Style = (Style)FindResource("M3EIconRound"),
            Padding = new Thickness(0),
            IsEnabled = !readOnly,
            ToolTip = Lang.T("删除小组件", "Remove widget"),
            Content = new PackIcon { Kind = PackIconKind.TrashCanOutline, Width = 20, Height = 20 },
        };
        removeButton.Click += (_, _) =>
        {
            if (readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            source.Widgets.RemoveAt(index);
            RebuildWidgetRows();
            LiveApply();
        };
        Grid.SetColumn(removeButton, 4);

        row1.Children.Add(widgetCombo);
        row1.Children.Add(edgeCombo);
        row1.Children.Add(removeButton);
        block.Children.Add(row1);

        // Row 2: position % + follow-thickness checkbox + size field (factor or physical px,
        // meaning follows the checkbox; a toggle re-fills the box under the new meaning).
        Grid row2 = new() { Margin = new Thickness(0, 8, 0, 0) };
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        System.Windows.Controls.TextBox offsetBox = CreateWidgetTextBox(Lang.T("位置 %", "Position %"));
        offsetBox.Text = (placement.Offset * 100).ToString(CultureInfo.InvariantCulture);
        offsetBox.TextChanged += (_, _) =>
        {
            if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            if (double.TryParse(offsetBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double pct))
            {
                source.Widgets[index].Offset = Math.Clamp(pct, 0, 100) / 100.0;
                LiveApply();
            }
        };
        Grid.SetColumn(offsetBox, 0);

        System.Windows.Controls.CheckBox followThicknessBox = new()
        {
            Content = Lang.T("随厚度", "Follow thickness"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = !readOnly,
        };
        if (TryFindResource("M3.OnSurface") is System.Windows.Media.Brush onSurface)
        {
            followThicknessBox.Foreground = onSurface;
        }

        System.Windows.Controls.TextBox sizeBox = CreateWidgetTextBox("");
        void ApplySizeMeaning(bool follow)
        {
            HintAssist.SetHint(sizeBox, follow
                ? Lang.T("尺寸系数", "Size factor")
                : Lang.T("尺寸 px", "Size px"));
            sizeBox.Text = (follow ? placement.SizeFactor : placement.Size).ToString(CultureInfo.InvariantCulture);
        }

        followThicknessBox.IsChecked = placement.FollowThickness;
        ApplySizeMeaning(placement.FollowThickness);
        followThicknessBox.Checked += (_, _) =>
        {
            if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            source.Widgets[index].FollowThickness = true;
            ApplySizeMeaning(true);
            LiveApply();
        };
        followThicknessBox.Unchecked += (_, _) =>
        {
            if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            source.Widgets[index].FollowThickness = false;
            ApplySizeMeaning(false);
            LiveApply();
        };
        Grid.SetColumn(followThicknessBox, 2);

        sizeBox.TextChanged += (_, _) =>
        {
            if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
            {
                return;
            }

            if (!double.TryParse(sizeBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double value))
            {
                return; // unparseable/empty text leaves the model untouched
            }

            WidgetPlacement target = source.Widgets[index];
            if (target.FollowThickness)
            {
                target.SizeFactor = Math.Clamp(value, 0.1, 8);
            }
            else
            {
                target.Size = Math.Clamp(value, 4, 2000);
            }

            LiveApply();
        };
        Grid.SetColumn(sizeBox, 4);

        row2.Children.Add(offsetBox);
        row2.Children.Add(followThicknessBox);
        row2.Children.Add(sizeBox);
        block.Children.Add(row2);

        // Rows 3+: the widget's declared settings (none when the widget is unregistered or
        // declares nothing). Values live in placement.Settings; blank removes the key (default).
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

                block.Children.Add(BuildSettingEditor(index, source, setting, current, readOnly));
            }
        }

        return block;
    }

    /// <summary>One editor control for a declared <see cref="WidgetSetting"/>, writing straight
    /// back into the displayed placement's settings map.</summary>
    private UIElement BuildSettingEditor(int index, Profile source, WidgetSetting setting, string current, bool readOnly)
    {
        switch (setting.Kind)
        {
            case WidgetSettingKind.Boolean:
            {
                System.Windows.Controls.CheckBox box = new()
                {
                    Content = setting.Label,
                    FontSize = 14,
                    Margin = new Thickness(0, 8, 0, 0),
                    IsEnabled = !readOnly,
                };
                if (TryFindResource("M3.OnSurface") is System.Windows.Media.Brush onSurface)
                {
                    box.Foreground = onSurface;
                }

                box.IsChecked = string.Equals(current, "true", StringComparison.OrdinalIgnoreCase) || current == "1";
                box.Checked += (_, _) => SetSettingValue(index, source, setting.Key, "true", readOnly);
                box.Unchecked += (_, _) => SetSettingValue(index, source, setting.Key, "false", readOnly);
                return box;
            }

            case WidgetSettingKind.Choice when setting.Choices.Count > 0:
            {
                System.Windows.Controls.ComboBox combo = new()
                {
                    Style = (Style)FindResource("MaterialDesignComboBox"),
                    FontSize = 14,
                    Margin = new Thickness(0, 8, 0, 0),
                    IsEnabled = !readOnly,
                    ItemsSource = setting.Choices,
                };
                combo.SelectedItem = setting.Choices.Contains(current)
                    ? current
                    : setting.Choices.Contains(setting.DefaultValue) ? setting.DefaultValue : null;
                combo.SelectionChanged += (_, _) =>
                {
                    if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
                    {
                        return;
                    }

                    if (combo.SelectedItem is string value)
                    {
                        SetSettingValue(index, source, setting.Key, value, readOnly);
                    }
                };
                return combo;
            }

            default: // Text / Integer
            {
                System.Windows.Controls.TextBox box = CreateWidgetTextBox(setting.Label);
                box.Text = current;
                box.TextChanged += (_, _) =>
                {
                    if (_widgetRowsRebuilding || readOnly || index >= source.Widgets.Count)
                    {
                        return;
                    }

                    string text = box.Text.Trim();
                    if (setting.Kind == WidgetSettingKind.Integer)
                    {
                        if (int.TryParse(text, out int value))
                        {
                            SetSettingValue(index, source, setting.Key, value.ToString(CultureInfo.InvariantCulture), readOnly);
                        }

                        return; // unparseable integers never reach the model
                    }

                    SetSettingValue(index, source, setting.Key, text, readOnly);
                };
                return box;
            }
        }
    }

    /// <summary>Writes one declared-setting value into the placement; blank removes the key
    /// (the widget then falls back to its default).</summary>
    private void SetSettingValue(int index, Profile source, string key, string value, bool readOnly)
    {
        if (readOnly || index >= source.Widgets.Count)
        {
            return;
        }

        WidgetPlacement placement = source.Widgets[index];
        if (string.IsNullOrWhiteSpace(value))
        {
            placement.Settings.Remove(key);
        }
        else
        {
            placement.Settings[key] = value;
        }

        LiveApply();
    }

    /// <summary>M3 outlined text field matching the dialog's other numeric fields.</summary>
    private System.Windows.Controls.TextBox CreateWidgetTextBox(string hint)
    {
        System.Windows.Controls.TextBox box = new()
        {
            Style = (Style)FindResource("M3ETextBox"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        };
        HintAssist.SetHint(box, hint);
        if (TryFindResource("M3.SC.High") is System.Windows.Media.Brush high)
        {
            HintAssist.SetHintPaddingBrush(box, high);
        }

        return box;
    }

    /// <summary>Add button: appends a fresh placement of the first registered widget to the
    /// selected profile (disabled while the list follows the default plan).</summary>
    private void WidgetAddButton_Click(object sender, RoutedEventArgs e)
    {
        bool isDefault = string.Equals(_selectedProfileKey, "default", StringComparison.OrdinalIgnoreCase);
        if (!isDefault && WidgetsFollowBox.IsChecked != true)
        {
            return; // following the default plan's list: nothing editable here
        }

        if (WidgetRegistry.Widgets.Count == 0)
        {
            ShowSnackbar(Lang.T("尚未导入小组件，请先点击“导入组件…”", "No widgets yet — click “Import widget…” first"));
            return;
        }

        GetSelectedProfile().Widgets.Add(new WidgetPlacement
        {
            WidgetId = WidgetRegistry.Widgets[0].Id,
            Edge = "top",
            Offset = 0.5,
            FollowThickness = true,
            SizeFactor = 1.0,
            Size = 32,
        });
        RebuildWidgetRows();
        LiveApply();
    }

    /// <summary>Import button: picks a widget DLL (no owner window — a transparent Topmost
    /// owner renders the modal dialog unreliably) and registers it through the widget registry.</summary>
    private void WidgetImportButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Widget DLL (*.dll)|*.dll",
        };
        bool? ok;
        try
        {
            ok = dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            ShowSnackbar(Lang.T("导入失败：对话框无法打开 ", "Import failed: dialog unavailable ") + ex.Message);
            return;
        }

        if (ok != true)
        {
            return;
        }

        if (WidgetRegistry.TryImport(dialog.FileName, out string error))
        {
            RebuildWidgetRows(); // every widget combo must see the newly registered plugins
            LiveApply();
            ShowSnackbar(Lang.T("已导入组件", "Widget imported"));
        }
        else
        {
            ShowSnackbar(error); // TryImport's message is already user-readable
        }
    }
}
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

        // Single compact row: labeled widget selector + labeled edge selector + settings popup
        // button + round remove button. All other fields live in the popup (labeled rows).
        Grid row1 = new() { Margin = new Thickness(0, 4, 0, 0) };
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock widgetLabel = new()
        {
            Text = Lang.T("组件", "Widget"),
            FontSize = 14,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (TryFindResource("M3.OnSurface") is System.Windows.Media.Brush rowLabelBrush)
        {
            widgetLabel.Foreground = rowLabelBrush;
        }

        TextBlock edgeLabel = new()
        {
            Text = Lang.T("边", "Edge"),
            FontSize = 14,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (TryFindResource("M3.OnSurface") is System.Windows.Media.Brush edgeLabelBrush)
        {
            edgeLabel.Foreground = edgeLabelBrush;
        }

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
        Grid.SetColumn(widgetCombo, 2);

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
        Grid.SetColumn(edgeCombo, 6);

        System.Windows.Controls.Button settingsButton = new()
        {
            Style = (Style)FindResource("M3EIconRound"),
            Padding = new Thickness(0),
            IsEnabled = !readOnly,
            ToolTip = Lang.T("小组件设置", "Widget settings"),
            Content = new PackIcon { Kind = PackIconKind.Tune, Width = 20, Height = 20 },
        };
        settingsButton.Click += (_, _) => OpenWidgetSettingsPopup(source, index, readOnly);
        Grid.SetColumn(settingsButton, 8);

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
        Grid.SetColumn(removeButton, 10);

        Grid.SetColumn(widgetLabel, 0);
        Grid.SetColumn(edgeLabel, 4);
        row1.Children.Add(widgetLabel);
        row1.Children.Add(widgetCombo);
        row1.Children.Add(edgeLabel);
        row1.Children.Add(edgeCombo);
        row1.Children.Add(settingsButton);
        row1.Children.Add(removeButton);
        block.Children.Add(row1);

        return block;
    }

    /// <summary>M3 outlined text field matching the dialog's other numeric fields.</summary>
    private System.Windows.Controls.TextBox CreateWidgetTextBox(string hint)
    {
        System.Windows.Controls.TextBox box = new()
        {
            Style = (Style)FindResource("M3ETextBox"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0), // uniform popup row spacing (matches labeled rows)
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
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FlowForge.App.ViewModels;

namespace FlowForge.App.Controls;

/// <summary>
/// 根据 ConfigField 元数据承载六类配置编辑器的属性面板控件。
/// </summary>
public sealed class ConfigFieldEditor : UserControl
{
    /// <summary>
    /// 获取控件支持的编辑器名称。
    /// </summary>
    public static IReadOnlyList<string> SupportedEditors { get; } = Array.AsReadOnly(
        new[] { "TextBox", "NumericUpDown", "ComboBox", "FilePicker", "MultilineText", "Password" });

    /// <summary>
    /// 当前字段属性。
    /// </summary>
    public static readonly StyledProperty<ConfigFieldViewModel?> FieldProperty =
        AvaloniaProperty.Register<ConfigFieldEditor, ConfigFieldViewModel?>(nameof(Field));

    /// <summary>
    /// 获取或设置当前字段。
    /// </summary>
    public ConfigFieldViewModel? Field
    {
        get => GetValue(FieldProperty);
        set => SetValue(FieldProperty, value);
    }

    private ConfigFieldViewModel? observedField;
    private Control? editor;
    private bool isSynchronizing;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FieldProperty)
        {
            if (observedField is not null)
            {
                observedField.PropertyChanged -= OnFieldPropertyChanged;
            }

            observedField = change.NewValue as ConfigFieldViewModel;
            editor = BuildEditor(observedField);
            Content = editor;
            if (observedField is not null)
            {
                observedField.PropertyChanged += OnFieldPropertyChanged;
            }
        }
    }

    private Control? BuildEditor(ConfigFieldViewModel? field)
    {
        if (field is null)
        {
            return null;
        }

        return field.Editor switch
        {
            "TextBox" => BuildTextBox(field, multiline: false),
            "MultilineText" => BuildTextBox(field, multiline: true),
            "NumericUpDown" => BuildNumericBox(field),
            "ComboBox" => BuildComboBox(field),
            "FilePicker" => BuildFilePicker(field),
            "Password" => BuildPasswordBox(field),
            _ => BuildTextBox(field, multiline: false),
        };
    }

    private TextBox BuildTextBox(ConfigFieldViewModel field, bool multiline)
    {
        var textBox = new TextBox
        {
            Text = Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = multiline ? 88 : 34,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        textBox.Classes.Add("inspector-input");
        textBox.LostFocus += (_, _) =>
        {
            if (!isSynchronizing)
            {
                _ = field.CommitAsync(textBox.Text);
            }
        };
        return textBox;
    }

    private NumericUpDown BuildNumericBox(ConfigFieldViewModel field)
    {
        var numeric = new NumericUpDown
        {
            Value = ToDecimal(field.Value),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        numeric.Classes.Add("inspector-input");
        if (field.Descriptor.Min is { } min)
        {
            numeric.Minimum = (decimal)min;
        }

        if (field.Descriptor.Max is { } max)
        {
            numeric.Maximum = (decimal)max;
        }

        numeric.ValueChanged += (_, args) =>
        {
            if (!isSynchronizing)
            {
                _ = field.CommitAsync(args.NewValue);
            }
        };
        return numeric;
    }

    private ComboBox BuildComboBox(ConfigFieldViewModel field)
    {
        var comboBox = new ComboBox
        {
            ItemsSource = field.Options,
            SelectedItem = Convert.ToString(field.Value, CultureInfo.InvariantCulture),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        comboBox.Classes.Add("inspector-input");
        comboBox.SelectionChanged += (_, _) =>
        {
            if (!isSynchronizing)
            {
                _ = field.CommitAsync(comboBox.SelectedItem);
            }
        };
        return comboBox;
    }

    private static Grid BuildFilePicker(ConfigFieldViewModel field)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var textBox = new TextBox
        {
            Text = Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty,
            IsReadOnly = true,
            Watermark = "选择文件路径…",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        textBox.Classes.Add("inspector-input");
        Grid.SetColumn(textBox, 0);

        var button = new Button
        {
            Content = "浏览…",
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        button.Classes.Add("btn-subtle");
        button.Click += async (_, _) => await field.PickFileAsync();
        Grid.SetColumn(button, 1);

        grid.Children.Add(textBox);
        grid.Children.Add(button);
        return grid;
    }

    private static Grid BuildPasswordBox(ConfigFieldViewModel field)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var textBox = new TextBox
        {
            PasswordChar = '●',
            Watermark = "输入密钥（安全加密存储）",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        textBox.Classes.Add("inspector-input");
        textBox.LostFocus += async (_, _) =>
        {
            await field.CommitAsync(textBox.Text);
            textBox.Clear();
        };
        Grid.SetColumn(textBox, 0);

        var clearButton = new Button
        {
            Content = "清除",
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        clearButton.Classes.Add("btn-subtle");
        clearButton.Click += async (_, _) =>
        {
            await field.ClearSecretAsync();
            textBox.Clear();
        };
        Grid.SetColumn(clearButton, 1);

        grid.Children.Add(textBox);
        grid.Children.Add(clearButton);
        return grid;
    }

    private static decimal? ToDecimal(object? value)
    {
        return value is null
            ? null
            : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    private void OnFieldPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is ConfigFieldViewModel field
            && string.Equals(args.PropertyName, nameof(ConfigFieldViewModel.Value), StringComparison.Ordinal))
        {
            SynchronizeEditorValue(field);
        }
    }

    private void SynchronizeEditorValue(ConfigFieldViewModel field)
    {
        if (isSynchronizing || field.IsPassword)
        {
            return;
        }

        isSynchronizing = true;
        try
        {
            switch (editor)
            {
                case TextBox textBox:
                    textBox.Text = ToText(field.Value);
                    break;
                case NumericUpDown numeric:
                    numeric.Value = ToDecimal(field.Value);
                    break;
                case ComboBox comboBox:
                    comboBox.SelectedItem = Convert.ToString(field.Value, CultureInfo.InvariantCulture);
                    break;
                case Panel { Children.Count: > 0 } filePicker
                    when filePicker.Children[0] is TextBox filePath:
                    filePath.Text = ToText(field.Value);
                    break;
            }
        }
        finally
        {
            isSynchronizing = false;
        }
    }

    private static string ToText(object? value)
    {
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }
}

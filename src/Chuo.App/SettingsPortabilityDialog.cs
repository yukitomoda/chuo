using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Chuo.Core.Settings;

namespace Chuo.App;

/// <summary>
/// エクスポートまたはインポートする対象をチェックボックスで選ぶダイアログ（設計 9.1）。
/// 確定したら選択内容を、取り消したら null を返す。
/// </summary>
public sealed class SettingsPortabilityDialog : Window
{
    private readonly List<(PortabilityTarget Target, CheckBox Check)> _items = [];
    private readonly Button _confirm;

    public SettingsPortabilityDialog(string title, string confirmLabel, IReadOnlyList<PortabilityTarget> targets)
    {
        Title = title;
        Icon = App.LoadWindowIcon();
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _confirm = new Button
        {
            Content = confirmLabel,
            IsDefault = true,
            Classes = { "accent" },
            MinWidth = 100,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        var cancel = new Button
        {
            Content = "キャンセル",
            IsCancel = true,
            MinWidth = 88,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        _confirm.Click += (_, _) => Close(BuildSelection());
        cancel.Click += (_, _) => Close(null);

        var list = new StackPanel { Spacing = 8 };
        foreach (var target in targets)
        {
            Control label = target.Detail is null
                ? new TextBlock { Text = target.Label }
                : new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = target.Label },
                        new TextBlock { Text = target.Detail, FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap },
                    },
                };
            var check = new CheckBox
            {
                Content = label,
                IsChecked = target.DefaultSelected && target.IsAvailable,
                IsEnabled = target.IsAvailable,
            };
            check.IsCheckedChanged += (_, _) => UpdateConfirmState();
            _items.Add((target, check));
            list.Children.Add(check);
        }

        var selectAll = new Button { Content = "すべて選択", FontSize = 12, Padding = new Thickness(8, 4) };
        selectAll.Click += (_, _) => SetAll(true);
        var clearAll = new Button { Content = "すべて解除", FontSize = 12, Padding = new Thickness(8, 4) };
        clearAll.Click += (_, _) => SetAll(false);

        var header = new DockPanel();
        var bulkButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { selectAll, clearAll } };
        DockPanel.SetDock(bulkButtons, Dock.Right);
        header.Children.Add(bulkButtons);
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { _confirm, cancel },
        };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                header,
                new ScrollViewer { MaxHeight = 360, Content = list },
                actions,
            },
        };

        UpdateConfirmState();
    }

    private void SetAll(bool selected)
    {
        foreach (var (target, check) in _items)
        {
            if (target.IsAvailable)
            {
                check.IsChecked = selected;
            }
        }
        UpdateConfirmState();
    }

    private void UpdateConfirmState() =>
        _confirm.IsEnabled = _items.Any(p => p.Target.IsAvailable && p.Check.IsChecked == true);

    private PortabilitySelection BuildSelection()
    {
        var includeGeneral = false;
        var includeItems = false;
        var plugins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (target, check) in _items)
        {
            if (!target.IsAvailable || check.IsChecked != true)
            {
                continue;
            }
            switch (target.Id)
            {
                case SettingsPortability.GeneralId:
                    includeGeneral = true;
                    break;
                case SettingsPortability.ItemsId:
                    includeItems = true;
                    break;
                default:
                    plugins.Add(target.Id);
                    break;
            }
        }
        return new PortabilitySelection(includeGeneral, plugins, includeItems);
    }

    /// <summary>ダイアログを開き、確定したら選択内容を返す。取り消したら null。</summary>
    public static Task<PortabilitySelection?> ChooseAsync(
        Window owner, string title, string confirmLabel, IReadOnlyList<PortabilityTarget> targets) =>
        new SettingsPortabilityDialog(title, confirmLabel, targets).ShowDialog<PortabilitySelection?>(owner);
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Chuo.Abstractions;
using Chuo.Core.Platform;
using Chuo.Core.Skins;
using Microsoft.Extensions.Logging;

namespace Chuo.App;

/// <summary>
/// プラグインからの通知を、フォーカスを奪わない最前面のウィンドウで画面の右下に並べて出す（設計 8 章）。
/// ユーザーが閉じるか操作を選ぶまで残る。現在のスキンを反映し、スキンが変われば表示中の通知にも即座に適用する。
/// </summary>
public sealed class NotificationService : INotifier, IDisposable
{
    private const double MarginDip = 16;
    private const double GapDip = 10;

    private readonly ISystemSound _sound;
    private readonly SkinService _skins;
    private readonly ILogger<NotificationService> _logger;
    private readonly List<NotificationWindow> _open = [];

    public NotificationService(ISystemSound sound, SkinService skins, ILogger<NotificationService> logger)
    {
        _sound = sound;
        _skins = skins;
        _logger = logger;
        _skins.Changed += OnSkinChanged;
    }

    public void Show(Notification notification) =>
        Dispatcher.UIThread.Post(() => ShowOnUiThread(notification));

    /// <summary>開いている通知をすべて閉じる。アプリの終了時に UI スレッドで呼ぶ。</summary>
    public void CloseAll()
    {
        foreach (var window in _open.ToArray())
        {
            window.Close();
        }
    }

    public void Dispose() => _skins.Changed -= OnSkinChanged;

    private void OnSkinChanged()
    {
        foreach (var window in _open)
        {
            window.ApplySkin(_skins.Current, _skins.LightFallback, _skins.DarkFallback);
        }
        Reposition();
    }

    private void ShowOnUiThread(Notification notification)
    {
        var window = new NotificationWindow(notification, _skins.Current, _skins.LightFallback, _skins.DarkFallback, _logger);
        _open.Add(window);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.BoundsProperty)
            {
                Reposition();
            }
        };
        window.Closed += (_, _) =>
        {
            _open.Remove(window);
            Reposition();
        };
        window.Show();
        Reposition();

        if (notification.PlaySound)
        {
            try
            {
                _sound.PlayNotification();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "通知音を鳴らせなかった");
            }
        }
    }

    /// <summary>開いている通知を、メインの画面の右下に下から積み上げて並べる。</summary>
    private void Reposition()
    {
        if (_open.Count == 0)
        {
            return;
        }
        var screen = _open[0].Screens.Primary ?? _open[0].Screens.All.FirstOrDefault();
        if (screen is null)
        {
            return;
        }
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var margin = (int)Math.Round(MarginDip * scale);
        var gap = (int)Math.Round(GapDip * scale);
        var bottom = area.Y + area.Height - margin;

        foreach (var window in _open)
        {
            var width = (int)Math.Round((window.Bounds.Width > 0 ? window.Bounds.Width : window.Width) * scale);
            var height = (int)Math.Round((window.Bounds.Height > 0 ? window.Bounds.Height : 110) * scale);
            var x = area.X + area.Width - width - margin;
            var y = bottom - height;
            window.Position = new PixelPoint(x, y);
            bottom = y - gap;
        }
    }
}

/// <summary>通知1件分のウィンドウ。フォーカスを奪わずに最前面に出し、閉じるまで残す。</summary>
internal sealed class NotificationWindow : Window
{
    private const string BackgroundKey = "ChuoNotifyBackground";
    private const string BorderKey = "ChuoNotifyBorder";
    private const string AccentKey = "ChuoNotifyAccent";
    private const string TextKey = "ChuoNotifyText";
    private const string SubtextKey = "ChuoNotifySubtext";
    private const string ErrorKey = "ChuoNotifyError";
    private const string TitleFontSizeKey = "ChuoNotifyTitleFontSize";
    private const string MessageFontSizeKey = "ChuoNotifyMessageFontSize";
    private const string InputFontSizeKey = "ChuoNotifyInputFontSize";
    private const string FeedbackFontSizeKey = "ChuoNotifyFeedbackFontSize";
    private const string ButtonFontSizeKey = "ChuoNotifyButtonFontSize";

    private static readonly string[] InputBackgroundKeys = ["TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused"];
    private static readonly string[] InputBorderKeys = ["TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused"];
    private static readonly string[] InputForegroundKeys = ["TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused"];
    private static readonly string[] InputPlaceholderKeys = ["TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused"];

    private readonly ILogger _logger;
    private Skin? _skin;
    private Skin _lightFallback = SkinCatalog.BuiltIn(SkinBase.Light);
    private Skin _darkFallback = SkinCatalog.BuiltIn(SkinBase.Dark);

    public NotificationWindow(Notification notification, Skin? skin, Skin lightFallback, Skin darkFallback, ILogger logger)
    {
        _logger = logger;
        Title = notification.Title;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;

        ApplySkin(skin, lightFallback, darkFallback);
        ActualThemeVariantChanged += (_, _) =>
        {
            if (_skin is null)
            {
                ApplySkin(null, _lightFallback, _darkFallback);
            }
        };

        var body = new StackPanel { Margin = new Thickness(14, 12), Spacing = 6 };
        var title = new TextBlock
        {
            Text = notification.Title,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        BindResource(title, TextBlock.FontSizeProperty, TitleFontSizeKey);
        BindResource(title, TextBlock.ForegroundProperty, TextKey);
        body.Children.Add(title);

        if (!string.IsNullOrWhiteSpace(notification.Message))
        {
            var message = new TextBlock
            {
                Text = notification.Message,
                TextWrapping = TextWrapping.Wrap,
            };
            BindResource(message, TextBlock.FontSizeProperty, MessageFontSizeKey);
            BindResource(message, TextBlock.ForegroundProperty, SubtextKey);
            body.Children.Add(message);
        }

        if (notification.Input is { } input)
        {
            body.Children.Add(BuildInputSection(input, logger));
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 6, 0, 0),
        };
        if (notification.Actions is not null)
        {
            foreach (var action in notification.Actions)
            {
                var button = new Button { Content = action.Label };
                BindResource(button, Button.FontSizeProperty, ButtonFontSizeKey);
                button.Click += (_, _) =>
                {
                    try
                    {
                        action.Execute();
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "通知の操作「{Label}」に失敗した", action.Label);
                    }
                    Close();
                };
                buttons.Children.Add(button);
            }
        }
        var close = new Button { Content = "閉じる", Classes = { "accent" } };
        BindResource(close, Button.FontSizeProperty, ButtonFontSizeKey);
        close.Click += (_, _) => Close();
        buttons.Children.Add(close);
        body.Children.Add(buttons);

        var accent = new Border { Width = 4 };
        BindResource(accent, Border.BackgroundProperty, AccentKey);
        DockPanel.SetDock(accent, Dock.Left);

        var layout = new DockPanel { Children = { accent, body } };
        var frame = new Border { BorderThickness = new Thickness(1), Child = layout };
        BindResource(frame, Border.BackgroundProperty, BackgroundKey);
        BindResource(frame, Border.BorderBrushProperty, BorderKey);
        Content = frame;
    }

    /// <summary>スキンを通知ウィンドウに反映する。null なら OS のライト／ダークに従う。UI スレッドで呼ぶ。</summary>
    internal void ApplySkin(Skin? skin, Skin lightFallback, Skin darkFallback)
    {
        _skin = skin;
        _lightFallback = lightFallback;
        _darkFallback = darkFallback;

        var light = skin ?? lightFallback;
        var dark = skin ?? darkFallback;
        Resources.ThemeDictionaries[ThemeVariant.Light] = CreateResources(light);
        Resources.ThemeDictionaries[ThemeVariant.Dark] = CreateResources(dark);

        var current = skin ?? (ActualThemeVariant == ThemeVariant.Dark ? dark : light);
        Width = current.Notification.Width;
        if (current.FontFamily is { Length: > 0 } family)
        {
            FontFamily = new FontFamily(family);
        }
        else
        {
            ClearValue(FontFamilyProperty);
        }
    }

    private ResourceDictionary CreateResources(Skin skin)
    {
        var dark = skin.Base == SkinBase.Dark;
        var n = skin.Notification;
        var resources = new ResourceDictionary
        {
            [BackgroundKey] = TryBrush(n.Background, dark ? "#2B2B2B" : "#FFFFFF"),
            [BorderKey] = TryBrush(n.Border, dark ? "#4A4A4A" : "#C8C8C8"),
            [AccentKey] = TryBrush(n.Accent, dark ? "#60CDFF" : "#0067C0"),
            [TextKey] = TryBrush(n.Text, dark ? "#FFFFFFFF" : "#E4000000"),
            [SubtextKey] = TryBrush(n.Subtext, dark ? "#B3FFFFFF" : "#9E000000"),
            [ErrorKey] = TryBrush(n.Error, dark ? "#FF99A4" : "#C42B1C"),
            [TitleFontSizeKey] = n.TitleFontSize,
            [MessageFontSizeKey] = n.MessageFontSize,
            [InputFontSizeKey] = n.InputFontSize,
            [FeedbackFontSizeKey] = Math.Max(9, n.MessageFontSize - 1),
            [ButtonFontSizeKey] = Math.Max(12, n.InputFontSize),
        };

        var textBrush = (SolidColorBrush)resources[TextKey]!;
        var subtextBrush = (SolidColorBrush)resources[SubtextKey]!;
        foreach (var key in InputForegroundKeys)
        {
            resources[key] = textBrush;
        }
        foreach (var key in InputPlaceholderKeys)
        {
            resources[key] = subtextBrush;
        }
        if (n.InputBackground is { } inputBackground && TryParseColor(inputBackground, out var bgColor))
        {
            var brush = new SolidColorBrush(bgColor);
            foreach (var key in InputBackgroundKeys)
            {
                resources[key] = brush;
            }
        }
        if (n.InputBorder is { } inputBorder && TryParseColor(inputBorder, out var borderColor))
        {
            var brush = new SolidColorBrush(borderColor);
            foreach (var key in InputBorderKeys)
            {
                resources[key] = brush;
            }
        }
        return resources;
    }

    private SolidColorBrush TryBrush(string color, string fallback) =>
        TryParseColor(color, out var parsed)
            ? new SolidColorBrush(parsed)
            : new SolidColorBrush(Color.Parse(fallback));

    private bool TryParseColor(string value, out Color color)
    {
        if (Color.TryParse(value, out color))
        {
            return true;
        }
        _logger.LogWarning("通知スキンの色「{Color}」を解釈できなかった", value);
        return false;
    }

    private Control BuildInputSection(NotificationInput input, ILogger logger)
    {
        var textBox = new TextBox
        {
            PlaceholderText = input.Placeholder,
            MinHeight = 30,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        BindResource(textBox, TextBox.FontSizeProperty, InputFontSizeKey);
        var submitButton = new Button
        {
            Content = input.SubmitLabel,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        BindResource(submitButton, Button.FontSizeProperty, ButtonFontSizeKey);
        DockPanel.SetDock(submitButton, Dock.Right);

        var row = new DockPanel { LastChildFill = true };
        row.Children.Add(submitButton);
        row.Children.Add(textBox);

        var feedback = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
        };
        BindResource(feedback, TextBlock.FontSizeProperty, FeedbackFontSizeKey);
        var feedbackBinding = BindResource(feedback, TextBlock.ForegroundProperty, SubtextKey);
        var lastIsError = false;

        void ShowFeedback(string? text, bool isError)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                feedback.Text = "";
                feedback.IsVisible = false;
                return;
            }
            feedback.Text = text;
            if (lastIsError != isError)
            {
                feedbackBinding.Dispose();
                feedbackBinding = BindResource(feedback, TextBlock.ForegroundProperty, isError ? ErrorKey : SubtextKey);
                lastIsError = isError;
            }
            feedback.IsVisible = true;
        }

        void TrySubmit()
        {
            string? error;
            try
            {
                error = input.Submit(textBox.Text ?? "");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "通知の入力操作「{Label}」に失敗した", input.SubmitLabel);
                ShowFeedback("処理に失敗しました", isError: true);
                return;
            }

            if (error is null)
            {
                Close();
            }
            else
            {
                ShowFeedback(error, isError: true);
                textBox.Focus();
            }
        }

        textBox.TextChanged += (_, _) =>
        {
            if (input.Preview is null)
            {
                ShowFeedback(null, isError: false);
                return;
            }
            try
            {
                var (text, isError) = input.Preview(textBox.Text ?? "");
                ShowFeedback(text, isError);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "通知の入力プレビューに失敗した");
                ShowFeedback(null, isError: false);
            }
        };

        textBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                TrySubmit();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };

        submitButton.Click += (_, _) => TrySubmit();

        return new StackPanel
        {
            Margin = new Thickness(0, 4, 0, 0),
            Spacing = 4,
            Children = { row, feedback },
        };
    }

    private static IDisposable BindResource(Control control, AvaloniaProperty property, string key) =>
        control.Bind(property, control.GetResourceObservable(key, value => value ?? AvaloniaProperty.UnsetValue));
}

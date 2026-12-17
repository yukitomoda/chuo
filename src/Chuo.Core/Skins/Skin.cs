using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chuo.Core.Skins;

/// <summary>スキンの土台。Fluent のライトかダークかと、省いた値の既定を決める。</summary>
public enum SkinBase
{
    Light,
    Dark,
}

/// <summary>背景の画像の広げ方。</summary>
public enum SkinImageStretch
{
    /// <summary>縦横の比を保ち、ウィンドウを覆うまで広げる（はみ出した分は切る）。</summary>
    UniformToFill,

    /// <summary>縦横の比を保ち、ウィンドウに収まるように広げる。</summary>
    Uniform,

    /// <summary>縦横の比を変えて、ウィンドウに合わせる。</summary>
    Fill,

    /// <summary>広げない。</summary>
    None,
}

/// <summary>
/// スキンのフォルダの <c>skin.jsonc</c>（設計 8.1）。省いた値は <see cref="Base"/> の既定を使う。
/// 色は <c>#RRGGBB</c> か <c>#AARRGGBB</c>。
/// </summary>
public sealed class SkinFile
{
    /// <summary>設定画面に出す名前。省けばフォルダの名前。</summary>
    public string? Name { get; set; }

    public SkinBase Base { get; set; } = SkinBase.Light;

    public SkinFont? Font { get; set; }

    public SkinWindowSize? Window { get; set; }

    public SkinColors? Colors { get; set; }

    public SkinImage? BackgroundImage { get; set; }

    /// <summary>通知ウィンドウ（リマインダーなど）の見た目。省いた値はスキンの色や既定を使う。</summary>
    public SkinNotification? Notification { get; set; }
}

public sealed class SkinFont
{
    public string? Family { get; set; }

    /// <summary>入力欄の文字の大きさ。</summary>
    public double? InputSize { get; set; }

    /// <summary>項目のタイトルの文字の大きさ。</summary>
    public double? TitleSize { get; set; }

    /// <summary>項目のサブタイトルなど、小さい文字の大きさ。</summary>
    public double? SubtitleSize { get; set; }
}

public sealed class SkinWindowSize
{
    public double? Width { get; set; }
}

/// <summary>色。背景と入力欄の色を省くと Fluent のテーマの色、文字の色を省くと土台（ライトかダーク）の色を使う。</summary>
public sealed class SkinColors
{
    public string? Background { get; set; }
    public string? Text { get; set; }
    /// <summary>サブタイトルなどの控えめな文字。省けば <see cref="Text"/>。</summary>
    public string? Subtext { get; set; }
    public string? InputBackground { get; set; }
    public string? InputBorder { get; set; }
    /// <summary>選んでいる行の背景。</summary>
    public string? Selected { get; set; }
    /// <summary>選んでいる行にマウスを重ねたときの背景。</summary>
    public string? SelectedHover { get; set; }
    /// <summary>マウスを重ねた行の背景。</summary>
    public string? Hover { get; set; }
    /// <summary>Ctrl+Shift を押している間（管理者として実行）の、選んでいる行の背景。</summary>
    public string? Admin { get; set; }
    /// <summary>アクションの失敗の知らせ。</summary>
    public string? Error { get; set; }
    /// <summary>更新の知らせなど、押せる文字。</summary>
    public string? Link { get; set; }
    /// <summary>アクションパネルの区切りの線。</summary>
    public string? Separator { get; set; }
}

public sealed class SkinImage
{
    /// <summary>画像のパス。スキンのフォルダからの相対パスか、絶対パス。</summary>
    public string? Path { get; set; }

    /// <summary>画像の不透明度（0〜1）。文字を読みやすくするため、薄くして使う。</summary>
    public double Opacity { get; set; } = 1;

    public SkinImageStretch Stretch { get; set; } = SkinImageStretch.UniformToFill;
}

/// <summary>通知ウィンドウ（リマインダーなど）の大きさ・文字・色。省いた値はスキンの設定や既定を使う。</summary>
public sealed class SkinNotification
{
    public double? Width { get; set; }

    public SkinNotificationFont? Font { get; set; }

    public SkinNotificationColors? Colors { get; set; }
}

public sealed class SkinNotificationFont
{
    /// <summary>見出しの文字の大きさ。</summary>
    public double? TitleSize { get; set; }

    /// <summary>本文の文字の大きさ。</summary>
    public double? MessageSize { get; set; }

    /// <summary>再通知時間の入力欄の文字の大きさ。</summary>
    public double? InputSize { get; set; }
}

public sealed class SkinNotificationColors
{
    public string? Background { get; set; }
    public string? Border { get; set; }
    /// <summary>左端のアクセントバーの色。</summary>
    public string? Accent { get; set; }
    public string? Text { get; set; }
    /// <summary>本文やプレビューの控えめな文字の色。</summary>
    public string? Subtext { get; set; }
    public string? Error { get; set; }
    public string? InputBackground { get; set; }
    public string? InputBorder { get; set; }
}

/// <summary>既定と合わせた、実際に使うスキン。</summary>
/// <param name="Id">設定に書く値（<see cref="SkinCatalog.Light"/>、<see cref="SkinCatalog.Dark"/>、またはフォルダの名前）。</param>
/// <param name="BackgroundImagePath">背景の画像のフルパス。なければ null。</param>
public sealed record Skin(
    string Id,
    string Name,
    SkinBase Base,
    string? FontFamily,
    double InputFontSize,
    double TitleFontSize,
    double SubtitleFontSize,
    double Width,
    SkinPalette Colors,
    string? BackgroundImagePath,
    double BackgroundImageOpacity,
    SkinImageStretch BackgroundImageStretch,
    NotificationSkin Notification);

/// <summary>実際に使う通知ウィンドウの見た目。</summary>
public sealed record NotificationSkin(
    double Width,
    double TitleFontSize,
    double MessageFontSize,
    double InputFontSize,
    string Background,
    string Border,
    string Accent,
    string Text,
    string Subtext,
    string Error,
    string? InputBackground,
    string? InputBorder);

/// <summary>実際に使う色。null は Fluent のテーマの色を使う。文字の色は、省いても土台の色を決めておく。</summary>
public sealed record SkinPalette(
    string? Background,
    string Text,
    string Subtext,
    string? InputBackground,
    string? InputBorder,
    string Selected,
    string SelectedHover,
    string Hover,
    string Admin,
    string Error,
    string Link,
    string Separator);

/// <summary>
/// 同梱のスキン（ライト、ダーク、プリセット）と、設定のフォルダの <c>skins/</c> に置いたスキンの一覧と読み込み（設計 8.1）。
/// </summary>
public sealed class SkinCatalog(string directory, string? bundledDirectory = null)
{
    /// <summary>OS のライト／ダークに従う（設定の既定）。</summary>
    public const string FollowSystem = "";
    public const string Light = "light";
    public const string Dark = "dark";

    public const string FileName = "skin.jsonc";
    /// <summary>以前の拡張子。すでにあるスキンのために読み込みだけ対応を残す。</summary>
    public const string LegacyFileName = "skin.json";
    public const string SchemaFileName = "skin.schema.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string Directory { get; } = directory;

    /// <summary>本体に同梱するプリセットスキンのフォルダ。なければ null。</summary>
    public string? BundledDirectory { get; } = bundledDirectory;

    /// <summary>同梱のスキン。今のランチャーの見た目と同じ値。</summary>
    public static Skin BuiltIn(SkinBase @base) => @base == SkinBase.Dark
        ? Create(Dark, "ダーク", @base, null, null, null, null)
        : Create(Light, "ライト", @base, null, null, null, null);

    /// <summary>選べるスキン（OS に従う、ライト、ダーク、プリセット、ユーザーが置いたスキンの順）。</summary>
    public IReadOnlyList<(string Id, string Name)> List()
    {
        List<(string Id, string Name)> skins = [(FollowSystem, "OS に従う"), (Light, "ライト"), (Dark, "ダーク")];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { FollowSystem, Light, Dark };

        void AddFrom(string? root, bool overrideExisting)
        {
            if (root is null || !System.IO.Directory.Exists(root))
            {
                return;
            }
            foreach (var folder in System.IO.Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
            {
                var id = Path.GetFileName(folder);
                if (id is Light or Dark || ResolveFilePath(folder) is null)
                {
                    continue;
                }
                string name;
                try
                {
                    name = ReadFromFolder(folder).Name ?? id;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    name = id;
                }
                if (seen.Add(id))
                {
                    skins.Add((id, name));
                }
                else if (overrideExisting)
                {
                    // ユーザーが同じ ID のスキンを置いていれば、表示名もそちらを優先する
                    var index = skins.FindIndex(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                    if (index >= 0)
                    {
                        skins[index] = (id, name);
                    }
                }
            }
        }

        AddFrom(BundledDirectory, overrideExisting: false);
        AddFrom(Directory, overrideExisting: true);
        return skins;
    }

    /// <summary>
    /// スキンを読む。<see cref="FollowSystem"/> なら null（OS に従う）。読めないスキンは例外を投げる。
    /// </summary>
    public Skin? Load(string id) => id switch
    {
        FollowSystem => null,
        Light => BuiltIn(SkinBase.Light),
        Dark => BuiltIn(SkinBase.Dark),
        _ => LoadFromDirectory(id),
    };

    private Skin LoadFromDirectory(string id)
    {
        var folder = ResolveSkinFolder(id);
        return FromFile(id, folder, ReadFromFolder(folder));
    }

    /// <summary>ユーザーのスキンのフォルダを優先し、なければ同梱のプリセットスキンのフォルダを返す。</summary>
    private string ResolveSkinFolder(string id)
    {
        var userFolder = Path.Combine(Directory, id);
        if (ResolveFilePath(userFolder) is not null)
        {
            return userFolder;
        }
        if (BundledDirectory is not null)
        {
            var bundledFolder = Path.Combine(BundledDirectory, id);
            if (ResolveFilePath(bundledFolder) is not null)
            {
                return bundledFolder;
            }
        }
        return userFolder;
    }

    private static SkinFile ReadFromFolder(string folder)
    {
        var path = ResolveFilePath(folder) ?? Path.Combine(folder, FileName);
        return JsonSerializer.Deserialize<SkinFile>(File.ReadAllText(path), JsonOptions)
            ?? throw new JsonException($"{Path.GetFileName(path)} が空");
    }

    /// <summary><c>skin.jsonc</c> を優先し、なければ互換のため <c>skin.json</c> を返す。</summary>
    private static string? ResolveFilePath(string folder)
    {
        var primary = Path.Combine(folder, FileName);
        if (File.Exists(primary))
        {
            return primary;
        }
        var legacy = Path.Combine(folder, LegacyFileName);
        return File.Exists(legacy) ? legacy : null;
    }

    private static Skin FromFile(string id, string folder, SkinFile file)
    {
        var image = file.BackgroundImage?.Path is { Length: > 0 } path
            ? Path.GetFullPath(Path.Combine(folder, path))
            : null;
        return Create(id, file.Name ?? id, file.Base, file.Font, file.Window, file.Colors, file.Notification) with
        {
            BackgroundImagePath = image,
            BackgroundImageOpacity = Math.Clamp(file.BackgroundImage?.Opacity ?? 1, 0, 1),
            BackgroundImageStretch = file.BackgroundImage?.Stretch ?? SkinImageStretch.UniformToFill,
        };
    }

    private static Skin Create(
        string id, string name, SkinBase @base, SkinFont? font, SkinWindowSize? window,
        SkinColors? colors, SkinNotification? notification)
    {
        var dark = @base == SkinBase.Dark;
        var palette = new SkinPalette(
            Background: colors?.Background,
            // 文字の色は必ず決める。決めないと、一覧の文字が Fluent のテーマの色ではなく黒になる（ダークで読めない）
            Text: colors?.Text ?? (dark ? "#FFFFFFFF" : "#E4000000"),
            Subtext: colors?.Subtext ?? colors?.Text ?? (dark ? "#FFFFFFFF" : "#E4000000"),
            InputBackground: colors?.InputBackground,
            InputBorder: colors?.InputBorder,
            Selected: colors?.Selected ?? (dark ? "#2F4F6F" : "#D3E8FB"),
            SelectedHover: colors?.SelectedHover ?? (dark ? "#375C80" : "#C5E0F9"),
            Hover: colors?.Hover ?? (dark ? "#3A3A3A" : "#E6E6E6"),
            Admin: colors?.Admin ?? (dark ? "#6B4A1F" : "#FCDDB4"),
            Error: colors?.Error ?? "#CD5C5C",
            Link: colors?.Link ?? "#4682B4",
            Separator: colors?.Separator ?? "#4D808080");
        var nc = notification?.Colors;
        var nf = notification?.Font;
        var notificationSkin = new NotificationSkin(
            Width: Math.Clamp(notification?.Width ?? 360, 240, 1000),
            TitleFontSize: Positive(nf?.TitleSize, 15),
            MessageFontSize: Positive(nf?.MessageSize, 12),
            InputFontSize: Positive(nf?.InputSize, 13),
            Background: nc?.Background ?? colors?.Background ?? (dark ? "#2B2B2B" : "#FFFFFF"),
            Border: nc?.Border ?? colors?.Separator ?? (dark ? "#4A4A4A" : "#C8C8C8"),
            Accent: nc?.Accent ?? colors?.Link ?? colors?.InputBorder ?? (dark ? "#60CDFF" : "#0067C0"),
            Text: nc?.Text ?? palette.Text,
            Subtext: nc?.Subtext ?? colors?.Subtext ?? colors?.Text ?? (dark ? "#B3FFFFFF" : "#9E000000"),
            Error: nc?.Error ?? colors?.Error ?? (dark ? "#FF99A4" : "#C42B1C"),
            InputBackground: nc?.InputBackground ?? colors?.InputBackground,
            InputBorder: nc?.InputBorder ?? colors?.InputBorder);
        return new Skin(
            id, name, @base,
            FontFamily: font?.Family,
            InputFontSize: Positive(font?.InputSize, 22),
            TitleFontSize: Positive(font?.TitleSize, 15),
            SubtitleFontSize: Positive(font?.SubtitleSize, 11),
            Width: Math.Clamp(window?.Width ?? 680, 320, 2000),
            Colors: palette,
            BackgroundImagePath: null,
            BackgroundImageOpacity: 1,
            BackgroundImageStretch: SkinImageStretch.UniformToFill,
            Notification: notificationSkin);
    }

    private static double Positive(double? value, double fallback) => value is > 0 ? value.Value : fallback;

    /// <summary>
    /// スキンのフォルダを用意し、スキーマを書き出す。スキンのフォルダがまだ1つもなければ、作り方が分かるよう見本も置く。
    /// </summary>
    public string EnsureDirectory()
    {
        var hasSkins = System.IO.Directory.Exists(Directory) && System.IO.Directory.EnumerateDirectories(Directory).Any();
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(Path.Combine(Directory, SchemaFileName), SchemaJson);
        if (!hasSkins)
        {
            var sample = Path.Combine(Directory, "sample");
            System.IO.Directory.CreateDirectory(sample);
            File.WriteAllText(Path.Combine(sample, FileName), SampleJson);
        }
        return Directory;
    }

    /// <summary>スキンを作るときの見本。スキンのフォルダが空のときに置く。</summary>
    public const string SampleJson = """
        {
          "$schema": "../skin.schema.json",
          // 設定画面に出す名前
          "name": "見本",
          // light か dark。Fluent のテーマと、省いた値の既定を決める
          "base": "dark",
          "font": { "family": null, "inputSize": 22, "titleSize": 15, "subtitleSize": 11 },
          "window": { "width": 680 },
          // 色は #RRGGBB か #AARRGGBB。省くと base の色を使う
          "colors": {
            "background": "#1E1E2E",
            "text": "#CDD6F4",
            "subtext": "#A6ADC8",
            "inputBackground": "#313244",
            "inputBorder": "#89B4FA",
            "selected": "#45475A",
            "selectedHover": "#585B70",
            "hover": "#313244",
            "admin": "#6B4A1F",
            "error": "#F38BA8",
            "link": "#89B4FA",
            "separator": "#4D808080"
          },
          // 画像はこのフォルダからの相対パス。文字が読めるよう、opacity で薄くする
          "backgroundImage": { "path": null, "opacity": 0.3, "stretch": "uniformToFill" },
          // 通知ウィンドウ（リマインダーなど）の見た目。省いた項目は上の colors や既定を使う
          "notification": {
            "width": 360,
            "font": { "titleSize": 15, "messageSize": 12, "inputSize": 13 },
            "colors": {
              "background": "#1E1E2E",
              "border": "#4D808080",
              "accent": "#89B4FA",
              "text": "#CDD6F4",
              "subtext": "#A6ADC8",
              "error": "#F38BA8",
              "inputBackground": "#313244",
              "inputBorder": "#89B4FA"
            }
          }
        }
        """;

    /// <summary><c>skin.jsonc</c> の JSON Schema。エディタでの補完と検証のために <c>skins/skin.schema.json</c> に書き出す。</summary>
    public const string SchemaJson = """
        {
          "$schema": "http://json-schema.org/draft-07/schema#",
          "title": "chuo スキン",
          "description": "chuo のスキンの設定（skin.jsonc）。省いた値は base の既定を使う。",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "$schema": {
              "type": "string"
            },
            "name": {
              "type": ["string", "null"],
              "description": "設定画面に出す名前。省けばフォルダの名前。"
            },
            "base": {
              "type": "string",
              "enum": ["light", "dark"],
              "enumDescriptions": [
                "ライトテーマを土台にする",
                "ダークテーマを土台にする"
              ],
              "default": "light",
              "description": "スキンの土台。Fluent のライト／ダークと、省いた値の既定を決める。"
            },
            "font": {
              "type": ["object", "null"],
              "description": "文字の種類と大きさ。",
              "additionalProperties": false,
              "properties": {
                "family": {
                  "type": ["string", "null"],
                  "description": "フォント名。省けば OS の既定。"
                },
                "inputSize": {
                  "type": ["number", "null"],
                  "exclusiveMinimum": 0,
                  "default": 22,
                  "description": "入力欄の文字の大きさ。"
                },
                "titleSize": {
                  "type": ["number", "null"],
                  "exclusiveMinimum": 0,
                  "default": 15,
                  "description": "項目のタイトルの文字の大きさ。"
                },
                "subtitleSize": {
                  "type": ["number", "null"],
                  "exclusiveMinimum": 0,
                  "default": 11,
                  "description": "項目のサブタイトルなど、小さい文字の大きさ。"
                }
              }
            },
            "window": {
              "type": ["object", "null"],
              "description": "ウィンドウの大きさ。",
              "additionalProperties": false,
              "properties": {
                "width": {
                  "type": ["number", "null"],
                  "minimum": 320,
                  "maximum": 2000,
                  "default": 680,
                  "description": "ウィンドウの幅（320〜2000）。"
                }
              }
            },
            "colors": {
              "type": ["object", "null"],
              "description": "各部の色（#RRGGBB または #AARRGGBB）。省くと base の既定を使う。",
              "additionalProperties": false,
              "properties": {
                "background": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "ウィンドウの背景の色（#RRGGBB または #AARRGGBB）。省くと Fluent のテーマの色。"
                },
                "text": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "文字の色（#RRGGBB または #AARRGGBB）。省くと土台の色。"
                },
                "subtext": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "サブタイトルなどの控えめな文字の色（#RRGGBB または #AARRGGBB）。省くと text と同じ色。"
                },
                "inputBackground": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "入力欄の背景の色（#RRGGBB または #AARRGGBB）。省くと Fluent のテーマの色。"
                },
                "inputBorder": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "入力欄の枠の色（#RRGGBB または #AARRGGBB）。省くと Fluent のテーマの色。"
                },
                "selected": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "選んでいる行の背景の色（#RRGGBB または #AARRGGBB）。"
                },
                "selectedHover": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "選んでいる行にマウスを重ねたときの背景の色（#RRGGBB または #AARRGGBB）。"
                },
                "hover": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "マウスを重ねた行の背景の色（#RRGGBB または #AARRGGBB）。"
                },
                "admin": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "Ctrl+Shift を押している間（管理者として実行）の、選んでいる行の背景の色（#RRGGBB または #AARRGGBB）。"
                },
                "error": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "アクションの失敗の知らせの色（#RRGGBB または #AARRGGBB）。"
                },
                "link": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "更新の知らせなど、押せる文字の色（#RRGGBB または #AARRGGBB）。"
                },
                "separator": {
                  "type": ["string", "null"],
                  "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                  "description": "アクションパネルの区切りの線の色（#RRGGBB または #AARRGGBB）。"
                }
              }
            },
            "backgroundImage": {
              "type": ["object", "null"],
              "description": "背景の画像。",
              "additionalProperties": false,
              "properties": {
                "path": {
                  "type": ["string", "null"],
                  "description": "画像のパス（スキンのフォルダからの相対パス、または絶対パス）。"
                },
                "opacity": {
                  "type": "number",
                  "minimum": 0,
                  "maximum": 1,
                  "default": 1,
                  "description": "画像の不透明度（0〜1）。文字を読みやすくするため、薄くして使う。"
                },
                "stretch": {
                  "type": "string",
                  "enum": ["uniformToFill", "uniform", "fill", "none"],
                  "enumDescriptions": [
                    "縦横の比を保ち、ウィンドウを覆うまで広げる（はみ出した分は切る）",
                    "縦横の比を保ち、ウィンドウに収まるように広げる",
                    "縦横の比を変えて、ウィンドウに合わせる",
                    "広げない"
                  ],
                  "default": "uniformToFill",
                  "description": "画像の広げ方。"
                }
              }
            },
            "notification": {
              "type": ["object", "null"],
              "description": "通知ウィンドウ（リマインダーなど）の大きさ・文字・色。省いた項目はスキンの設定や既定を使う。",
              "additionalProperties": false,
              "properties": {
                "width": {
                  "type": ["number", "null"],
                  "minimum": 240,
                  "maximum": 1000,
                  "default": 360,
                  "description": "通知ウィンドウの幅（240〜1000）。"
                },
                "font": {
                  "type": ["object", "null"],
                  "description": "通知ウィンドウの文字の大きさ。",
                  "additionalProperties": false,
                  "properties": {
                    "titleSize": {
                      "type": ["number", "null"],
                      "exclusiveMinimum": 0,
                      "default": 15,
                      "description": "通知の見出しの文字の大きさ。"
                    },
                    "messageSize": {
                      "type": ["number", "null"],
                      "exclusiveMinimum": 0,
                      "default": 12,
                      "description": "通知の本文の文字の大きさ。"
                    },
                    "inputSize": {
                      "type": ["number", "null"],
                      "exclusiveMinimum": 0,
                      "default": 13,
                      "description": "再通知時間の入力欄の文字の大きさ。"
                    }
                  }
                },
                "colors": {
                  "type": ["object", "null"],
                  "description": "通知ウィンドウの各部の色（#RRGGBB または #AARRGGBB）。省いた項目はスキンの colors や既定を使う。",
                  "additionalProperties": false,
                  "properties": {
                    "background": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "通知ウィンドウの背景の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.background または既定。"
                    },
                    "border": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "通知ウィンドウの枠線の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.separator または既定。"
                    },
                    "accent": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "左端アクセントバーの色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.link・inputBorder または既定。"
                    },
                    "text": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "見出しなどの文字の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.text。"
                    },
                    "subtext": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "本文やプレビューの控えめな文字の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.subtext または既定。"
                    },
                    "error": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "エラー表示の文字の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.error または既定。"
                    },
                    "inputBackground": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "入力欄の背景の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.inputBackground または Fluent のテーマの色。"
                    },
                    "inputBorder": {
                      "type": ["string", "null"],
                      "pattern": "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                      "description": "入力欄の枠の色（#RRGGBB または #AARRGGBB）。省くとスキンの colors.inputBorder または Fluent のテーマの色。"
                    }
                  }
                }
              }
            }
          }
        }
        """;
}

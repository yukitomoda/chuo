using System.Text.Json;
using Chuo.Core.Skins;

namespace Chuo.Core.Tests;

public sealed class SkinTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "chuo-skins-" + Guid.NewGuid().ToString("N"));
    private readonly SkinCatalog _catalog;

    public SkinTests() => _catalog = new SkinCatalog(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private void Write(string id, string json)
    {
        Directory.CreateDirectory(Path.Combine(_root, id));
        File.WriteAllText(Path.Combine(_root, id, SkinCatalog.FileName), json);
    }

    [Fact]
    public void OS_に従うときは_null()
    {
        Assert.Null(_catalog.Load(SkinCatalog.FollowSystem));
    }

    [Fact]
    public void 同梱のスキンは今の見た目の値()
    {
        var dark = _catalog.Load(SkinCatalog.Dark)!;

        Assert.Equal(SkinBase.Dark, dark.Base);
        Assert.Equal("#2F4F6F", dark.Colors.Selected);
        Assert.Equal(22, dark.InputFontSize);
        Assert.Equal(680, dark.Width);
        Assert.Null(dark.Colors.Background);
        // 文字の色を決めないと、一覧の文字が黒になってダークで読めない
        Assert.Equal("#FFFFFFFF", dark.Colors.Text);
        Assert.Equal("#E4000000", _catalog.Load(SkinCatalog.Light)!.Colors.Text);
    }

    [Fact]
    public void 省いた値は土台の既定を使う()
    {
        Write("night", """
            {
              // コメントも書ける
              "base": "dark",
              "font": { "titleSize": 18 },
              "colors": { "text": "#EEEEEE", "selected": "#112233", },
              "backgroundImage": { "path": "bg.png", "opacity": 2 }
            }
            """);

        var skin = _catalog.Load("night")!;

        Assert.Equal("night", skin.Name);
        Assert.Equal(18, skin.TitleFontSize);
        Assert.Equal(22, skin.InputFontSize);
        Assert.Equal("#112233", skin.Colors.Selected);
        Assert.Equal("#375C80", skin.Colors.SelectedHover);
        // 控えめな文字は、省けば文字の色
        Assert.Equal("#EEEEEE", skin.Colors.Subtext);
        Assert.Equal(Path.Combine(_root, "night", "bg.png"), skin.BackgroundImagePath);
        Assert.Equal(1, skin.BackgroundImageOpacity);
    }

    [Fact]
    public void 一覧は同梱のスキンの後に_skin_json_のあるフォルダを並べる()
    {
        Write("b-skin", """{ "name": "ビー" }""");
        Write("a-skin", "{ broken");
        Directory.CreateDirectory(Path.Combine(_root, "empty"));

        Assert.Equal(
            [(SkinCatalog.FollowSystem, "OS に従う"), (SkinCatalog.Light, "ライト"), (SkinCatalog.Dark, "ダーク"), ("a-skin", "a-skin"), ("b-skin", "ビー")],
            _catalog.List());
    }

    [Fact]
    public void 壊れたスキンは例外()
    {
        Write("broken", "{ broken");

        Assert.ThrowsAny<JsonException>(() => _catalog.Load("broken"));
    }

    [Fact]
    public void 見本は読めるスキン()
    {
        Write("sample", SkinCatalog.SampleJson);

        var skin = _catalog.Load("sample")!;

        Assert.Equal("見本", skin.Name);
        Assert.Equal(SkinBase.Dark, skin.Base);
        Assert.Null(skin.BackgroundImagePath);
    }

    [Fact]
    public void EnsureDirectory_はスキーマを書き出し_空なら見本も置く()
    {
        _catalog.EnsureDirectory();

        Assert.True(File.Exists(Path.Combine(_root, SkinCatalog.SchemaFileName)));
        Assert.True(File.Exists(Path.Combine(_root, "sample", "skin.jsonc")));
        Assert.Equal("見本", _catalog.Load("sample")!.Name);

        // すでにスキンのフォルダがあるときは、見本を作り直さずスキーマだけを更新する
        Directory.Delete(Path.Combine(_root, "sample"), recursive: true);
        Write("custom", """{ "name": "自作" }""");
        File.WriteAllText(Path.Combine(_root, SkinCatalog.SchemaFileName), "old");

        _catalog.EnsureDirectory();

        Assert.Equal(SkinCatalog.SchemaJson, File.ReadAllText(Path.Combine(_root, SkinCatalog.SchemaFileName)));
        Assert.False(Directory.Exists(Path.Combine(_root, "sample")));
    }

    [Fact]
    public void 従来の_skin_json_も読み込め_skin_jsonc_が優先される()
    {
        var folder = Path.Combine(_root, "legacy");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, SkinCatalog.LegacyFileName), """{ "name": "旧スキン" }""");

        Assert.Contains(("legacy", "旧スキン"), _catalog.List());
        Assert.Equal("旧スキン", _catalog.Load("legacy")!.Name);

        // skin.jsonc を置いたらそちらを優先する
        File.WriteAllText(Path.Combine(folder, SkinCatalog.FileName), """{ "name": "新スキン" }""");
        Assert.Equal("新スキン", _catalog.Load("legacy")!.Name);
    }

    [Fact]
    public void 同梱のプリセットスキンが一覧に並び_同じIDのユーザースキンがあればそちらを優先する()
    {
        var bundled = Path.Combine(_root, "bundled");
        var user = Path.Combine(_root, "user");
        Directory.CreateDirectory(Path.Combine(bundled, "preset-a"));
        File.WriteAllText(Path.Combine(bundled, "preset-a", SkinCatalog.FileName), """{ "name": "プリセットA", "base": "dark" }""");
        Directory.CreateDirectory(Path.Combine(bundled, "preset-b"));
        File.WriteAllText(Path.Combine(bundled, "preset-b", SkinCatalog.FileName), """{ "name": "プリセットB", "base": "light" }""");

        var catalog = new SkinCatalog(user, bundled);

        Assert.Equal(
            [
                (SkinCatalog.FollowSystem, "OS に従う"),
                (SkinCatalog.Light, "ライト"),
                (SkinCatalog.Dark, "ダーク"),
                ("preset-a", "プリセットA"),
                ("preset-b", "プリセットB"),
            ],
            catalog.List());
        Assert.Equal("プリセットA", catalog.Load("preset-a")!.Name);

        // ユーザーが同じ ID のスキンを置くと上書きされる
        Directory.CreateDirectory(Path.Combine(user, "preset-a"));
        File.WriteAllText(Path.Combine(user, "preset-a", SkinCatalog.FileName), """{ "name": "自作A", "base": "light" }""");

        Assert.Contains(("preset-a", "自作A"), catalog.List());
        Assert.Equal(1, catalog.List().Count(s => s.Id == "preset-a"));
        Assert.Equal(SkinBase.Light, catalog.Load("preset-a")!.Base);
    }

    [Fact]
    public void アプリに同梱するすべてのプリセットスキンが読み込め_背景画像も存在する()
    {
        var bundled = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Chuo.App", "skins"));
        var catalog = new SkinCatalog(Path.Combine(_root, "empty-user"), bundled);
        var presets = catalog.List().Skip(3).ToList();

        Assert.Equal(5, presets.Count);
        foreach (var (id, _) in presets)
        {
            var skin = catalog.Load(id);
            Assert.NotNull(skin);
            if (skin.BackgroundImagePath is { } imagePath)
            {
                Assert.True(File.Exists(imagePath), $"背景画像が見つからない: {imagePath}");
            }
        }
    }

    [Fact]
    public void スキーマは_SkinFile_のすべての項目と選択肢を持つ()
    {
        using var doc = JsonDocument.Parse(SkinCatalog.SchemaJson);
        var root = doc.RootElement;
        var props = root.GetProperty("properties");

        static string[] ExpectedNames(Type type) =>
            [.. type.GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).Order()];
        static string[] SchemaPropertyNames(JsonElement element) =>
            [.. element.GetProperty("properties").EnumerateObject().Select(p => p.Name).Where(n => n != "$schema").Order()];
        static string[] SchemaEnumValues(JsonElement element) =>
            [.. element.GetProperty("enum").EnumerateArray().Select(e => e.GetString()!)];

        Assert.Equal(ExpectedNames(typeof(SkinFile)), SchemaPropertyNames(root));
        Assert.Equal(ExpectedNames(typeof(SkinFont)), SchemaPropertyNames(props.GetProperty("font")));
        Assert.Equal(ExpectedNames(typeof(SkinWindowSize)), SchemaPropertyNames(props.GetProperty("window")));
        Assert.Equal(ExpectedNames(typeof(SkinColors)), SchemaPropertyNames(props.GetProperty("colors")));
        Assert.Equal(ExpectedNames(typeof(SkinImage)), SchemaPropertyNames(props.GetProperty("backgroundImage")));
        var baseAnyOf = props.GetProperty("base").GetProperty("anyOf").EnumerateArray().ToList();
        var baseEnum = SchemaEnumValues(baseAnyOf[0]);
        Assert.Contains(SkinCatalog.Base, baseEnum);
        foreach (var builtIn in Enum.GetNames<SkinBase>().Select(JsonNamingPolicy.CamelCase.ConvertName))
        {
            Assert.Contains(builtIn, baseEnum);
        }
        Assert.Contains(baseAnyOf, item => item.TryGetProperty("type", out var t) && t.GetString() == "string");
        Assert.Equal(
            [.. Enum.GetNames<SkinImageStretch>().Select(JsonNamingPolicy.CamelCase.ConvertName)],
            SchemaEnumValues(props.GetProperty("backgroundImage").GetProperty("properties").GetProperty("stretch")));

        // draft-07 では $ref と並べた description が無視されるので、各項目に直接 type と description を書く
        foreach (var color in props.GetProperty("colors").GetProperty("properties").EnumerateObject())
        {
            Assert.True(color.Value.TryGetProperty("type", out _));
            Assert.True(color.Value.TryGetProperty("description", out _));
            Assert.False(color.Value.TryGetProperty("$ref", out _));
        }

        var notification = props.GetProperty("notification");
        var notificationProps = notification.GetProperty("properties");
        Assert.Equal(ExpectedNames(typeof(SkinNotification)), SchemaPropertyNames(notification));
        Assert.Equal(ExpectedNames(typeof(SkinNotificationFont)), SchemaPropertyNames(notificationProps.GetProperty("font")));
        Assert.Equal(ExpectedNames(typeof(SkinNotificationColors)), SchemaPropertyNames(notificationProps.GetProperty("colors")));
        foreach (var color in notificationProps.GetProperty("colors").GetProperty("properties").EnumerateObject())
        {
            Assert.True(color.Value.TryGetProperty("type", out _));
            Assert.True(color.Value.TryGetProperty("description", out _));
            Assert.False(color.Value.TryGetProperty("$ref", out _));
        }
    }

    [Fact]
    public void 通知スキンは省くと本体の色を引き継ぎ_指定した値で上書きできる()
    {
        // 同梱のライト・ダークは従来の通知ウィンドウ既定値
        var light = _catalog.Load(SkinCatalog.Light)!.Notification;
        Assert.Equal(360, light.Width);
        Assert.Equal("#FFFFFF", light.Background);
        Assert.Equal("#0067C0", light.Accent);
        Assert.Equal("#9E000000", light.Subtext);

        var dark = _catalog.Load(SkinCatalog.Dark)!.Notification;
        Assert.Equal("#2B2B2B", dark.Background);
        Assert.Equal("#60CDFF", dark.Accent);
        Assert.Equal("#B3FFFFFF", dark.Subtext);

        // notification を省いたスキンは colors から自動継承する
        Write("inherit", """
            {
              "base": "dark",
              "colors": {
                "background": "#181B28",
                "text": "#E6EAF5",
                "subtext": "#9AA5C4",
                "link": "#7AA2F7",
                "separator": "#4D7AA2F7",
                "error": "#F38BA8",
                "inputBackground": "#22263A",
                "inputBorder": "#5B7CFA"
              }
            }
            """);
        var inherited = _catalog.Load("inherit")!.Notification;
        Assert.Equal(360, inherited.Width);
        Assert.Equal(15, inherited.TitleFontSize);
        Assert.Equal("#181B28", inherited.Background);
        Assert.Equal("#4D7AA2F7", inherited.Border);
        Assert.Equal("#7AA2F7", inherited.Accent);
        Assert.Equal("#E6EAF5", inherited.Text);
        Assert.Equal("#9AA5C4", inherited.Subtext);
        Assert.Equal("#F38BA8", inherited.Error);
        Assert.Equal("#22263A", inherited.InputBackground);
        Assert.Equal("#5B7CFA", inherited.InputBorder);

        // notification を指定した項目だけ上書きする（幅は 240〜1000 に丸める）
        Write("override", """
            {
              "base": "dark",
              "colors": { "background": "#181B28", "text": "#E6EAF5" },
              "notification": {
                "width": 480,
                "font": { "titleSize": 20, "messageSize": 14, "inputSize": 15 },
                "colors": { "accent": "#FF8800", "border": "#FF8800" }
              }
            }
            """);
        var custom = _catalog.Load("override")!.Notification;
        Assert.Equal(480, custom.Width);
        Assert.Equal(20, custom.TitleFontSize);
        Assert.Equal(14, custom.MessageFontSize);
        Assert.Equal(15, custom.InputFontSize);
        Assert.Equal("#181B28", custom.Background);
        Assert.Equal("#FF8800", custom.Border);
        Assert.Equal("#FF8800", custom.Accent);
        Assert.Equal("#E6EAF5", custom.Text);
    }

    [Fact]
    public void base_に別スキンを指定して再帰的にカスケードできる()
    {
        Write("parent", """
            {
              "name": "親スキン",
              "base": "dark",
              "font": { "family": "Meiryo", "titleSize": 18 },
              "window": { "width": 720 },
              "colors": { "background": "#181B28", "text": "#EEEEEE", "selected": "#223344" },
              "notification": { "width": 420, "colors": { "accent": "#7AA2F7" } }
            }
            """);
        Write("middle", """
            {
              "name": "中間スキン",
              "base": "parent",
              "colors": { "text": "#FFFFFF", "hover": "#334455" },
              "notification": { "font": { "titleSize": 18 } }
            }
            """);
        Write("child", """
            {
              "base": "middle",
              "colors": { "background": "#220033" },
              "notification": { "colors": { "border": "#FF8800" } }
            }
            """);

        var skin = _catalog.Load("child")!;

        // 継承元の名前は引き継がず、自身のフォルダ名を使う
        Assert.Equal("child", skin.Name);
        Assert.Equal(SkinBase.Dark, skin.Base);
        Assert.Equal("Meiryo", skin.FontFamily);
        Assert.Equal(18, skin.TitleFontSize);
        Assert.Equal(720, skin.Width);
        Assert.Equal("#220033", skin.Colors.Background);
        Assert.Equal("#FFFFFF", skin.Colors.Text);
        // subtext は未指定なので、上書き後の text（#FFFFFF）から導出される
        Assert.Equal("#FFFFFF", skin.Colors.Subtext);
        Assert.Equal("#223344", skin.Colors.Selected);
        Assert.Equal("#334455", skin.Colors.Hover);
        // notification も階層をまたいでマージされ、未指定の background は上書き後の colors.background を引き継ぐ
        Assert.Equal(420, skin.Notification.Width);
        Assert.Equal(18, skin.Notification.TitleFontSize);
        Assert.Equal("#220033", skin.Notification.Background);
        Assert.Equal("#7AA2F7", skin.Notification.Accent);
        Assert.Equal("#FF8800", skin.Notification.Border);
        // 監視対象フォルダに親・中間・子に加えて dark と base も含まれる
        Assert.Contains(Path.Combine(_root, "parent"), skin.SourceDirectories);
        Assert.Contains(Path.Combine(_root, "middle"), skin.SourceDirectories);
        Assert.Contains(Path.Combine(_root, "child"), skin.SourceDirectories);
        Assert.Contains(Path.Combine(_root, SkinCatalog.Dark), skin.SourceDirectories);
        Assert.Contains(Path.Combine(_root, SkinCatalog.Base), skin.SourceDirectories);
    }

    [Fact]
    public void 共通の土台_base_は_light_や_dark_やすべてのスキンに引き継がれる()
    {
        // skins/base/skin.jsonc を置くと light・dark・別スキンすべてに共通の既定として効く
        Write("base", """
            {
              "font": { "family": "BIZ UDGothic", "titleSize": 17 },
              "window": { "width": 740 },
              "colors": { "error": "#FF2244" },
              "notification": { "width": 440 }
            }
            """);
        Write("dark", """
            {
              "base": "base",
              "colors": { "background": "#121212" }
            }
            """);
        Write("custom-dark", """
            {
              "name": "カスタムダーク",
              "base": "dark",
              "colors": { "selected": "#335577" }
            }
            """);
        Write("from-base", """
            {
              "name": "ベース直系",
              "base": "base",
              "colors": { "selected": "#AACCFF" }
            }
            """);

        // base・light・dark 自体は一覧の重複項目にならない
        var ids = _catalog.List().Select(s => s.Id).ToList();
        Assert.DoesNotContain(SkinCatalog.Base, ids);
        Assert.Equal(1, ids.Count(i => i == SkinCatalog.Light));
        Assert.Equal(1, ids.Count(i => i == SkinCatalog.Dark));

        var baseSkin = _catalog.Load(SkinCatalog.Base)!;
        Assert.Equal("BIZ UDGothic", baseSkin.FontFamily);
        Assert.Equal(740, baseSkin.Width);
        Assert.Equal(440, baseSkin.Notification.Width);

        // light は base を継承しつつライトテーマの色を使う
        var light = _catalog.Load(SkinCatalog.Light)!;
        Assert.Equal(SkinBase.Light, light.Base);
        Assert.Equal("BIZ UDGothic", light.FontFamily);
        Assert.Equal(17, light.TitleFontSize);
        Assert.Equal(740, light.Width);
        Assert.Equal("#E4000000", light.Colors.Text);
        Assert.Equal("#FF2244", light.Colors.Error);
        Assert.Equal(440, light.Notification.Width);

        // dark は base を継承し、さらに skins/dark の上書きも効く
        var dark = _catalog.Load(SkinCatalog.Dark)!;
        Assert.Equal(SkinBase.Dark, dark.Base);
        Assert.Equal("BIZ UDGothic", dark.FontFamily);
        Assert.Equal(740, dark.Width);
        Assert.Equal("#121212", dark.Colors.Background);
        Assert.Equal("#FFFFFFFF", dark.Colors.Text);
        Assert.Equal("#FF2244", dark.Colors.Error);
        Assert.Equal(440, dark.Notification.Width);

        // dark を継承したカスタムスキンも base → dark → custom-dark の順で引き継ぐ
        var customDark = _catalog.Load("custom-dark")!;
        Assert.Equal(SkinBase.Dark, customDark.Base);
        Assert.Equal("BIZ UDGothic", customDark.FontFamily);
        Assert.Equal(740, customDark.Width);
        Assert.Equal("#121212", customDark.Colors.Background);
        Assert.Equal("#335577", customDark.Colors.Selected);
        Assert.Equal("#FF2244", customDark.Colors.Error);
        Assert.Equal(440, customDark.Notification.Width);

        // base を直接指定しても継承できる
        var fromBase = _catalog.Load("from-base")!;
        Assert.Equal(SkinBase.Light, fromBase.Base);
        Assert.Equal("BIZ UDGothic", fromBase.FontFamily);
        Assert.Equal(740, fromBase.Width);
        Assert.Equal("#AACCFF", fromBase.Colors.Selected);
    }

    [Fact]
    public void base_スキンに別の_base_を書くとエラーになる()
    {
        Write("base", """{ "base": "dark" }""");

        var ex = Assert.Throws<InvalidDataException>(() => _catalog.Load(SkinCatalog.Light));
        Assert.Contains("base", ex.Message);
    }

    [Fact]
    public void カスケード時に背景画像の引き継ぎと部分上書きと明示的nullでの解除ができる()
    {
        Write("with-bg", """
            {
              "base": "dark",
              "colors": { "background": "#181B28" },
              "backgroundImage": { "path": "wall.png", "opacity": 0.4, "stretch": "uniform" }
            }
            """);
        Write("tweak-opacity", """
            {
              "base": "with-bg",
              "backgroundImage": { "opacity": 0.2 }
            }
            """);
        Write("clear-bg-null", """
            {
              "base": "with-bg",
              "colors": { "background": null },
              "backgroundImage": null
            }
            """);
        Write("clear-bg-path", """
            {
              "base": "with-bg",
              "backgroundImage": { "path": null }
            }
            """);

        var tweaked = _catalog.Load("tweak-opacity")!;
        Assert.Equal(Path.Combine(_root, "with-bg", "wall.png"), tweaked.BackgroundImagePath);
        Assert.Equal(0.2, tweaked.BackgroundImageOpacity);
        Assert.Equal(SkinImageStretch.Uniform, tweaked.BackgroundImageStretch);

        var clearedNull = _catalog.Load("clear-bg-null")!;
        Assert.Null(clearedNull.Colors.Background);
        Assert.Null(clearedNull.BackgroundImagePath);

        var clearedPath = _catalog.Load("clear-bg-path")!;
        Assert.Null(clearedPath.BackgroundImagePath);
    }

    [Fact]
    public void 同梱プリセットを_base_にして別IDや同IDでカスタマイズできる()
    {
        var bundled = Path.Combine(_root, "bundled");
        var user = Path.Combine(_root, "user");
        Directory.CreateDirectory(Path.Combine(bundled, "amber-coast"));
        File.WriteAllText(Path.Combine(bundled, "amber-coast", SkinCatalog.FileName), """
            {
              "name": "夕暮れの海岸",
              "base": "dark",
              "colors": { "background": "#231A2D", "text": "#FFF6EE", "link": "#FFB98A" },
              "backgroundImage": { "path": "amber-coast.png", "opacity": 0.48 }
            }
            """);

        // 別 ID でプリセットを継承
        Directory.CreateDirectory(Path.Combine(user, "my-amber"));
        File.WriteAllText(Path.Combine(user, "my-amber", SkinCatalog.FileName), """
            {
              "name": "カスタム夕暮れ",
              "base": "amber-coast",
              "notification": { "width": 480 }
            }
            """);

        // 同じ ID でプリセットを上書きしつつ base にプリセット自身を指定
        Directory.CreateDirectory(Path.Combine(user, "amber-coast"));
        File.WriteAllText(Path.Combine(user, "amber-coast", SkinCatalog.FileName), """
            {
              "name": "夕暮れの海岸（広め）",
              "base": "amber-coast",
              "window": { "width": 800 }
            }
            """);

        var catalog = new SkinCatalog(user, bundled);

        var myAmber = catalog.Load("my-amber")!;
        Assert.Equal("カスタム夕暮れ", myAmber.Name);
        Assert.Equal(SkinBase.Dark, myAmber.Base);
        Assert.Equal("#231A2D", myAmber.Colors.Background);
        Assert.Equal(Path.Combine(bundled, "amber-coast", "amber-coast.png"), myAmber.BackgroundImagePath);
        Assert.Equal(480, myAmber.Notification.Width);

        var overridden = catalog.Load("amber-coast")!;
        Assert.Equal("夕暮れの海岸（広め）", overridden.Name);
        Assert.Equal(SkinBase.Dark, overridden.Base);
        Assert.Equal("#231A2D", overridden.Colors.Background);
        Assert.Equal(800, overridden.Width);
        Assert.Equal(Path.Combine(bundled, "amber-coast", "amber-coast.png"), overridden.BackgroundImagePath);
    }

    [Fact]
    public void base_の循環参照や存在しないスキンや不正なIDは例外になる()
    {
        Write("self", """{ "base": "self" }""");
        Write("a", """{ "base": "b" }""");
        Write("b", """{ "base": "a" }""");
        Write("missing-base", """{ "base": "no-such-skin" }""");
        Write("bad-path", """{ "base": "../outside" }""");

        var selfEx = Assert.Throws<InvalidDataException>(() => _catalog.Load("self"));
        Assert.Contains("循環", selfEx.Message);

        var cycleEx = Assert.Throws<InvalidDataException>(() => _catalog.Load("a"));
        Assert.Contains("循環", cycleEx.Message);

        Assert.Throws<FileNotFoundException>(() => _catalog.Load("missing-base"));
        Assert.Throws<InvalidDataException>(() => _catalog.Load("bad-path"));
    }
}

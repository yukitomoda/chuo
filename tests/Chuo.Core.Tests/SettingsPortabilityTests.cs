using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Chuo.Abstractions;
using Chuo.Core.Items;
using Chuo.Core.Plugins;
using Chuo.Core.Settings;
using Chuo.Plugins.DailyFolder;
using Chuo.Plugins.Reminders;
using Chuo.Plugins.Shortcuts;
using Chuo.Plugins.WebSearch;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chuo.Core.Tests;

public sealed class SettingsPortabilityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "chuo-portability-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class SamplePortabilityOptions
    {
        [Display(Name = "通常")]
        public string Normal { get; set; } = "abc";

        [Display(Name = "フォルダ"), FolderPath]
        public string Folder { get; set; } = @"C:\Local";

        [Display(Name = "ファイル"), FilePath]
        public string File { get; set; } = @"C:\Local\a.txt";

        [Display(Name = "非可搬指定"), NonPortable]
        public string MachineOnly { get; set; } = "pc-1";

        [Display(Name = "可搬パス指定"), FolderPath, Portable]
        public string PortablePath { get; set; } = "relative";
    }

    [Fact]
    public void SettingsSchema_はパス属性と_NonPortable_を非可搬にし_Portable_で上書きできる()
    {
        var fields = SettingsSchema.Describe(typeof(SamplePortabilityOptions)).ToDictionary(f => f.Key);

        Assert.True(fields["normal"].IsPortable);
        Assert.False(fields["folder"].IsPortable);
        Assert.False(fields["file"].IsPortable);
        Assert.False(fields["machineOnly"].IsPortable);
        Assert.True(fields["portablePath"].IsPortable);
    }

    [Fact]
    public void 同梱プラグインの設定の可搬性が正しく分類される()
    {
        var daily = SettingsSchema.Describe(typeof(DailyFolderOptions)).ToDictionary(f => f.Key);
        Assert.False(daily["root"].IsPortable);
        Assert.True(daily["nameFormat"].IsPortable);
        Assert.True(daily["retentionDays"].IsPortable);
        Assert.True(daily["deleteEmptyFolders"].IsPortable);

        var shortcuts = SettingsSchema.Describe(typeof(ShortcutsOptions)).ToDictionary(f => f.Key);
        Assert.False(shortcuts["folders"].IsPortable);

        var web = SettingsSchema.Describe(typeof(WebSearchOptions)).ToDictionary(f => f.Key);
        Assert.True(web["engineName"].IsPortable);
        Assert.True(web["urlTemplate"].IsPortable);

        var reminders = SettingsSchema.Describe(typeof(ReminderOptions)).ToDictionary(f => f.Key);
        Assert.All(reminders.Values, f => Assert.True(f.IsPortable));
    }

    [Fact]
    public void エクスポートは選択した対象の可搬な設定だけを出力する()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["hotkey"] = "Ctrl+Space",
                ["maxResults"] = "10",
                ["skin"] = "midnight",
                ["ime:offOnShow"] = "false",
                ["window:screen"] = "Primary",
                ["rendering:useGpu"] = "true",
                ["plugins:chuo.dailyfolder:providers:DailyFolderCommands:keyword"] = "df",
                ["plugins:chuo.dailyfolder:settings:root"] = @"C:\Users\me\Daily",
                ["plugins:chuo.dailyfolder:settings:retentionDays"] = "14",
                ["plugins:chuo.websearch:settings:engineName"] = "DuckDuckGo",
            })
            .Build();

        PluginInfo[] plugins =
        [
            new("chuo.dailyfolder", "Daily Folder", "1.0.0", IsEnabled: true,
                [new ProviderInfo("DailyFolderCommands", "DailyFolderCommands", true, "daily", false, false)],
                [typeof(DailyFolderOptions)]),
            new("chuo.websearch", "Web Search", "1.0.0", IsEnabled: true,
                [new ProviderInfo("WebSearchProvider", "WebSearchProvider", true, "g", false, false)],
                [typeof(WebSearchOptions)]),
            new("chuo.calc", "電卓", "1.0.0", IsEnabled: false, [], []),
        ];

        var targets = SettingsPortability.DescribeExportTargets(plugins);
        Assert.Equal("除外: 置き場所", targets.Single(t => t.Id == "chuo.dailyfolder").Detail);
        Assert.False(targets.Single(t => t.Id == SettingsPortability.ItemsId).DefaultSelected);

        // Daily Folder と 電卓だけを選択（Web Search と 項目は外す）
        var selection = new PortabilitySelection(
            IncludeGeneral: true,
            PluginIds: new HashSet<string>(["chuo.dailyfolder", "chuo.calc"]),
            IncludeItems: false);

        var json = SettingsPortability.Export(selection, config, plugins);
        var package = SettingsPortability.Parse(json);

        Assert.Equal(SettingsPortability.CurrentFormatVersion, package.FormatVersion);
        Assert.NotNull(package.General);
        Assert.Equal("Ctrl+Space", package.General!["hotkey"]!.GetValue<string>());
        Assert.Equal(10, package.General["maxResults"]!.GetValue<int>());
        Assert.Equal("midnight", package.General["skin"]!.GetValue<string>());
        Assert.Null(package.General["rendering"]);

        Assert.Contains("chuo.dailyfolder", package.Plugins.Keys);
        Assert.Contains("chuo.calc", package.Plugins.Keys);
        Assert.DoesNotContain("chuo.websearch", package.Plugins.Keys);
        Assert.Null(package.Items);

        var dailySettings = package.Plugins["chuo.dailyfolder"]["settings"]!.AsObject();
        Assert.Null(dailySettings["root"]);
        Assert.Equal(14, dailySettings["retentionDays"]!.GetValue<int>());
        Assert.False(package.Plugins["chuo.calc"]["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task インポートは選択した可搬設定だけをマージし_非可搬な設定や未選択項目は壊さない()
    {
        Directory.CreateDirectory(_root);
        var settingsPath = Path.Combine(_root, "settings.json");
        var itemsPath = Path.Combine(_root, "items.json");

        // 移行先の既存設定（ローカルパス・描画設定・未選択プラグインの設定あり）
        File.WriteAllText(settingsPath, """
            {
              "hotkey": "Alt+Space",
              "rendering": { "useGpu": true },
              "plugins": {
                "chuo.dailyfolder": {
                  "settings": {
                    "root": "D:\\MyLocalDaily",
                    "retentionDays": 30
                  }
                },
                "chuo.websearch": {
                  "settings": { "engineName": "LocalEngine" }
                }
              }
            }
            """);

        using var preferences = new ItemPreferences(itemsPath, NullLogger<ItemPreferences>.Instance);
        preferences.SetFavorite("chuo.apps:local-app", true);

        // 悪意や手編集で非可搬の root や rendering が混ざっていても上書きしないことを確認
        var importJson = """
            {
              "formatVersion": 1,
              "general": {
                "hotkey": "Ctrl+Space",
                "skin": "paper",
                "rendering": { "useGpu": false },
                "window": { "screen": "Primary" }
              },
              "plugins": {
                "chuo.dailyfolder": {
                  "enabled": true,
                  "providers": {
                    "DailyFolderCommands": { "keyword": "df" }
                  },
                  "settings": {
                    "root": "C:\\OtherPc\\Daily",
                    "retentionDays": 7,
                    "deleteEmptyFolders": false
                  }
                },
                "chuo.websearch": {
                  "enabled": true,
                  "settings": { "engineName": "ImportedEngine" }
                },
                "chuo.unknown": {
                  "enabled": true
                }
              },
              "items": {
                "chuo.apps:shared-app": { "aliases": ["sh"] }
              }
            }
            """;

        PluginInfo[] installed =
        [
            new("chuo.dailyfolder", "Daily Folder", "1.0.0", IsEnabled: true,
                [new ProviderInfo("DailyFolderCommands", "DailyFolderCommands", true, "daily", false, false)],
                [typeof(DailyFolderOptions)]),
            new("chuo.websearch", "Web Search", "1.0.0", IsEnabled: true,
                [new ProviderInfo("WebSearchProvider", "WebSearchProvider", true, "g", false, false)],
                [typeof(WebSearchOptions)]),
        ];

        var package = SettingsPortability.Parse(importJson);
        var importTargets = SettingsPortability.DescribeImportTargets(package, installed);
        Assert.False(importTargets.Single(t => t.Id == "chuo.unknown").IsAvailable);

        var store = new SettingsStore(settingsPath);
        var selection = new PortabilitySelection(
            IncludeGeneral: true,
            PluginIds: new HashSet<string>(["chuo.dailyfolder", "chuo.unknown"]),
            IncludeItems: true);

        await SettingsPortability.ImportAsync(package, selection, store, () => installed, preferences);

        var written = JsonNode.Parse(File.ReadAllText(settingsPath))!.AsObject();
        Assert.Equal("Ctrl+Space", written["hotkey"]!.GetValue<string>());
        Assert.Equal("paper", written["skin"]!.GetValue<string>());
        Assert.Equal("Primary", written["window"]!["screen"]!.GetValue<string>());
        // 非可搬の rendering は維持される
        Assert.True(written["rendering"]!["useGpu"]!.GetValue<bool>());

        var daily = written["plugins"]!["chuo.dailyfolder"]!;
        Assert.Equal("df", daily["providers"]!["DailyFolderCommands"]!["keyword"]!.GetValue<string>());
        Assert.Equal(7, daily["settings"]!["retentionDays"]!.GetValue<int>());
        Assert.False(daily["settings"]!["deleteEmptyFolders"]!.GetValue<bool>());
        // 非可搬の root は上書きされず移行先の値が残る
        Assert.Equal(@"D:\MyLocalDaily", daily["settings"]!["root"]!.GetValue<string>());

        // 未選択のプラグインと未導入プラグインは触られない
        Assert.Equal("LocalEngine", written["plugins"]!["chuo.websearch"]!["settings"]!["engineName"]!.GetValue<string>());
        Assert.Null(written["plugins"]!["chuo.unknown"]);

        // items は既存を残しつつマージされる
        Assert.True(preferences.Current.IsFavorite("chuo.apps:local-app"));
        Assert.Equal(["sh"], preferences.Current.AliasesOf("chuo.apps:shared-app").Select(a => a.Text));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"formatVersion": 99}""")]
    [InlineData("""{"formatVersion": 1}""")]
    [InlineData("not json")]
    public void 不正なエクスポートファイルはエラーになる(string json)
    {
        Assert.Throws<InvalidDataException>(() => SettingsPortability.Parse(json));
    }
}

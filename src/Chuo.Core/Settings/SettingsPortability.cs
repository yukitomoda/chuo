using System.Text.Json;
using System.Text.Json.Nodes;
using Chuo.Core.Items;
using Chuo.Core.Plugins;
using Chuo.Core.Search;
using Microsoft.Extensions.Configuration;

namespace Chuo.Core.Settings;

/// <summary>エクスポートまたはインポートの選択画面に出す1項目。</summary>
/// <param name="Id">選択の識別子（<see cref="SettingsPortability.GeneralId"/>、<see cref="SettingsPortability.ItemsId"/>、またはプラグイン ID）。</param>
/// <param name="Label">画面に出す名前。</param>
/// <param name="Detail">補足（除外される非可搬項目など）。</param>
/// <param name="DefaultSelected">初期状態でチェックを入れるか。</param>
/// <param name="IsAvailable">この環境で選択できるか（未導入のプラグインは false）。</param>
public sealed record PortabilityTarget(
    string Id, string Label, string? Detail, bool DefaultSelected, bool IsAvailable = true);

/// <summary>エクスポートまたはインポートで選んだ対象。</summary>
public sealed record PortabilitySelection(
    bool IncludeGeneral, IReadOnlySet<string> PluginIds, bool IncludeItems);

/// <summary>インポートするファイルから読み込んだ内容。</summary>
public sealed record SettingsExportPackage(
    int FormatVersion,
    JsonObject? General,
    IReadOnlyDictionary<string, JsonObject> Plugins,
    JsonObject? Items);

/// <summary>
/// 可搬な設定のエクスポートとインポート（設計 9.1）。
/// 環境依存の設定（自動起動、描画設定、フォルダやファイルのパス、キャッシュ等）は対象外にし、
/// インポート時も移行先の非可搬な設定を壊さずにマージする。
/// </summary>
public static class SettingsPortability
{
    public const int CurrentFormatVersion = 1;
    public const string GeneralId = "$general";
    public const string ItemsId = "$items";

    private static readonly JsonNodeOptions CaseInsensitiveNodeOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonNodeOptions CaseSensitiveNodeOptions = new() { PropertyNameCaseInsensitive = false };

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>エクスポート画面に出す選択肢の一覧を作る。</summary>
    public static IReadOnlyList<PortabilityTarget> DescribeExportTargets(IReadOnlyList<PluginInfo> plugins)
    {
        var targets = new List<PortabilityTarget>
        {
            new(GeneralId, "一般", "ホットキー・表示件数・スキン・IME・ウィンドウ", DefaultSelected: true),
        };
        foreach (var plugin in plugins.OrderBy(p => p.Name, StringComparer.CurrentCulture))
        {
            var excluded = NonPortableFieldNames(plugin);
            var detail = !plugin.IsEnabled
                ? "無効状態のみ出力"
                : excluded.Count > 0
                    ? $"除外: {string.Join("、", excluded)}"
                    : null;
            targets.Add(new PortabilityTarget(plugin.Id, $"プラグイン: {plugin.Name}", detail, DefaultSelected: true));
        }
        targets.Add(new PortabilityTarget(ItemsId, "項目（エイリアス・お気に入り・無視）", "環境依存の ID を含む", DefaultSelected: false));
        return targets;
    }

    /// <summary>インポート画面に出す選択肢の一覧を作る。</summary>
    public static IReadOnlyList<PortabilityTarget> DescribeImportTargets(
        SettingsExportPackage package, IReadOnlyList<PluginInfo> installedPlugins)
    {
        var byId = installedPlugins.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var targets = new List<PortabilityTarget>();

        if (package.General is not null)
        {
            targets.Add(new PortabilityTarget(GeneralId, "一般", "描画設定と自動起動は維持", DefaultSelected: true));
        }

        foreach (var (id, _) in package.Plugins.OrderBy(p => byId.TryGetValue(p.Key, out var info) ? info.Name : p.Key, StringComparer.CurrentCulture))
        {
            if (byId.TryGetValue(id, out var installed))
            {
                var excluded = NonPortableFieldNames(installed);
                var detail = excluded.Count > 0 ? $"維持: {string.Join("、", excluded)}" : null;
                targets.Add(new PortabilityTarget(installed.Id, $"プラグイン: {installed.Name}", detail, DefaultSelected: true));
            }
            else
            {
                targets.Add(new PortabilityTarget(id, $"プラグイン: {id}（未導入）", "この環境にないため対象外", DefaultSelected: false, IsAvailable: false));
            }
        }

        if (package.Items is not null)
        {
            targets.Add(new PortabilityTarget(ItemsId, "項目（エイリアス・お気に入り・無視）", "既存の別項目は維持してマージ", DefaultSelected: true));
        }

        return targets;
    }

    /// <summary>選択した対象の可搬な設定を JSON 文字列として出力する。</summary>
    public static string Export(
        PortabilitySelection selection,
        IConfiguration configuration,
        IReadOnlyList<PluginInfo> plugins,
        ItemPreferences? preferences = null,
        TimeProvider? time = null)
    {
        var root = new JsonObject
        {
            ["formatVersion"] = CurrentFormatVersion,
            ["exportedAt"] = (time ?? TimeProvider.System).GetLocalNow().ToString("O"),
        };

        if (selection.IncludeGeneral)
        {
            var current = new ChuoSettings();
            configuration.Bind(current);
            root["general"] = new JsonObject
            {
                ["hotkey"] = current.Hotkey,
                ["maxResults"] = current.MaxResults,
                ["skin"] = current.Skin,
                ["ime"] = new JsonObject { ["offOnShow"] = current.Ime.OffOnShow },
                ["window"] = new JsonObject { ["screen"] = current.Window.Screen.ToString() },
            };
        }

        var pluginsObj = new JsonObject();
        foreach (var plugin in plugins.OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (!selection.PluginIds.Contains(plugin.Id))
            {
                continue;
            }
            var pluginObj = new JsonObject { ["enabled"] = plugin.IsEnabled };
            if (plugin.IsEnabled)
            {
                if (plugin.Providers.Count > 0)
                {
                    var providersObj = new JsonObject();
                    foreach (var provider in plugin.Providers)
                    {
                        var keywordKey = ProviderRegistry.ProviderSettingKey(plugin.Id, provider.Name, ProviderRegistry.KeywordKey);
                        var keyword = configuration[keywordKey] ?? provider.DefaultKeyword ?? "";
                        var provObj = new JsonObject { ["keyword"] = keyword };
                        if (provider.CanIncludeInGlobal)
                        {
                            var globalKey = ProviderRegistry.ProviderSettingKey(plugin.Id, provider.Name, ProviderRegistry.IncludeInGlobalKey);
                            var includeInGlobal = bool.TryParse(configuration[globalKey], out var parsed)
                                ? parsed
                                : provider.DefaultIncludeInGlobal;
                            provObj["includeInGlobal"] = includeInGlobal;
                        }
                        providersObj[provider.Name] = provObj;
                    }
                    pluginObj["providers"] = providersObj;
                }

                var settingsObj = ExportPluginSettings(plugin, configuration);
                if (settingsObj.Count > 0)
                {
                    pluginObj["settings"] = settingsObj;
                }
            }
            pluginsObj[plugin.Id] = pluginObj;
        }
        if (pluginsObj.Count > 0)
        {
            root["plugins"] = pluginsObj;
        }

        if (selection.IncludeItems && preferences is not null)
        {
            root["items"] = preferences.ExportJson();
        }

        return root.ToJsonString(WriteOptions);
    }

    /// <summary>エクスポートされた JSON を読み込み、形式を検証する。</summary>
    public static SettingsExportPackage Parse(string json)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(json, CaseSensitiveNodeOptions, ReadOptions) as JsonObject
                ?? throw new InvalidDataException("設定ファイルの形式が正しくない");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"JSON を読めなかった: {ex.Message}", ex);
        }

        if (FindProperty(root, "formatVersion") is not JsonValue versionValue || !versionValue.TryGetValue<int>(out var version))
        {
            throw new InvalidDataException("chuo の設定エクスポートファイルではない（formatVersion がない）");
        }
        if (version != CurrentFormatVersion)
        {
            throw new InvalidDataException($"対応していない設定ファイルのバージョン（{version}）");
        }

        var general = FindProperty(root, "general") as JsonObject;
        var items = FindProperty(root, "items") as JsonObject;
        var plugins = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        if (FindProperty(root, "plugins") is JsonObject pluginsObj)
        {
            foreach (var (id, node) in pluginsObj)
            {
                if (node is JsonObject pluginObj)
                {
                    plugins[id] = pluginObj;
                }
            }
        }

        if (general is null && plugins.Count == 0 && items is null)
        {
            throw new InvalidDataException("インポートできる設定が含まれていない");
        }

        return new SettingsExportPackage(version, general, plugins, items);
    }

    /// <summary>選択した対象の可搬な設定を、現在の設定ファイルへマージ反映する。</summary>
    public static async Task ImportAsync(
        SettingsExportPackage package,
        PortabilitySelection selection,
        SettingsStore store,
        Func<IReadOnlyList<PluginInfo>> getPlugins,
        ItemPreferences? preferences = null,
        Func<Task>? reloadEnabledPluginsAsync = null)
    {
        var pluginsById = getPlugins().ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

        // 現在は無効だがインポートで有効化されるプラグインは、先に有効化して読み込んでから可搬設定を検証・反映する
        var newlyEnabled = new List<(string Key, JsonNode? Value)>();
        foreach (var id in selection.PluginIds)
        {
            if (package.Plugins.TryGetValue(id, out var pluginObj)
                && pluginsById.TryGetValue(id, out var installed)
                && !installed.IsEnabled
                && TryGetBool(pluginObj, "enabled", out var enabled) && enabled)
            {
                newlyEnabled.Add((PluginManager.EnabledKey(installed.Id), null));
            }
        }
        if (newlyEnabled.Count > 0)
        {
            store.SetMany(newlyEnabled);
            if (reloadEnabledPluginsAsync is not null)
            {
                await reloadEnabledPluginsAsync();
                pluginsById = getPlugins().ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
            }
        }

        var updates = new List<(string Key, JsonNode? Value)>();

        if (selection.IncludeGeneral && package.General is { } general)
        {
            CollectGeneralUpdates(general, updates);
        }

        foreach (var id in selection.PluginIds)
        {
            if (!package.Plugins.TryGetValue(id, out var pluginObj) || !pluginsById.TryGetValue(id, out var installed))
            {
                continue;
            }
            CollectPluginUpdates(installed, pluginObj, updates);
        }

        if (updates.Count > 0)
        {
            store.SetMany(updates);
        }

        if (selection.IncludeItems && package.Items is { } items && preferences is not null)
        {
            preferences.MergeJson(items);
        }
    }

    private static JsonObject ExportPluginSettings(PluginInfo plugin, IConfiguration configuration)
    {
        var result = new JsonObject(CaseInsensitiveNodeOptions);
        var section = configuration.GetSection(PluginManager.SettingsSection(plugin.Id));
        foreach (var type in plugin.SettingsTypes)
        {
            foreach (var field in SettingsSchema.Describe(type))
            {
                if (!field.IsPortable)
                {
                    continue;
                }
                result[field.Key] = field.ToJson(field.Read(section));
            }
        }
        return result;
    }

    private static void CollectGeneralUpdates(JsonObject general, List<(string Key, JsonNode? Value)> updates)
    {
        if (TryGetString(general, "hotkey", out var hotkey) && !string.IsNullOrWhiteSpace(hotkey))
        {
            updates.Add(("hotkey", JsonValue.Create(hotkey)));
        }
        if (TryGetInt(general, "maxResults", out var maxResults) && maxResults >= 1)
        {
            updates.Add(("maxResults", JsonValue.Create(maxResults)));
        }
        if (TryGetString(general, "skin", out var skin))
        {
            updates.Add(("skin", skin.Length == 0 ? null : JsonValue.Create(skin)));
        }
        if (FindProperty(general, "ime") is JsonObject ime && TryGetBool(ime, "offOnShow", out var offOnShow))
        {
            updates.Add(("ime:offOnShow", JsonValue.Create(offOnShow)));
        }
        if (FindProperty(general, "window") is JsonObject window
            && TryGetString(window, "screen", out var screen)
            && Enum.TryParse<LauncherScreen>(screen, ignoreCase: true, out var parsedScreen))
        {
            updates.Add(($"{ChuoSettings.WindowSection}:screen", JsonValue.Create(parsedScreen.ToString())));
        }
    }

    private static void CollectPluginUpdates(PluginInfo plugin, JsonObject pluginObj, List<(string Key, JsonNode? Value)> updates)
    {
        if (TryGetBool(pluginObj, "enabled", out var enabled))
        {
            updates.Add((PluginManager.EnabledKey(plugin.Id), enabled ? null : JsonValue.Create(false)));
        }

        if (FindProperty(pluginObj, "providers") is JsonObject providersObj)
        {
            foreach (var provider in plugin.Providers)
            {
                if (FindProperty(providersObj, provider.Name) is not JsonObject provObj)
                {
                    continue;
                }
                if (TryGetString(provObj, "keyword", out var keyword))
                {
                    var key = ProviderRegistry.ProviderSettingKey(plugin.Id, provider.Name, ProviderRegistry.KeywordKey);
                    updates.Add((key, JsonValue.Create(keyword.Trim())));
                }
                if (provider.CanIncludeInGlobal && TryGetBool(provObj, "includeInGlobal", out var includeInGlobal))
                {
                    var key = ProviderRegistry.ProviderSettingKey(plugin.Id, provider.Name, ProviderRegistry.IncludeInGlobalKey);
                    updates.Add((key, JsonValue.Create(includeInGlobal)));
                }
            }
        }

        if (FindProperty(pluginObj, "settings") is JsonObject settingsObj)
        {
            var prefix = PluginManager.SettingsSection(plugin.Id);
            foreach (var type in plugin.SettingsTypes)
            {
                foreach (var field in SettingsSchema.Describe(type))
                {
                    // 非可搬な設定はインポートファイルに含まれていても上書きしない
                    if (!field.IsPortable)
                    {
                        continue;
                    }
                    if (TryFindProperty(settingsObj, field.Key, out var node))
                    {
                        updates.Add(($"{prefix}:{field.Key}", node?.DeepClone()));
                    }
                }
            }
        }
    }

    private static List<string> NonPortableFieldNames(PluginInfo plugin) =>
        [.. plugin.SettingsTypes
            .SelectMany(SettingsSchema.Describe)
            .Where(f => !f.IsPortable)
            .Select(f => f.DisplayName)];

    private static JsonNode? FindProperty(JsonObject obj, string name) =>
        TryFindProperty(obj, name, out var node) ? node : null;

    private static bool TryFindProperty(JsonObject obj, string name, out JsonNode? value)
    {
        foreach (var (key, node) in obj)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
            {
                value = node;
                return true;
            }
        }
        value = null;
        return false;
    }

    private static bool TryGetString(JsonObject obj, string name, out string value)
    {
        if (FindProperty(obj, name) is JsonValue json && json.TryGetValue<string>(out var s))
        {
            value = s;
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryGetBool(JsonObject obj, string name, out bool value)
    {
        if (FindProperty(obj, name) is JsonValue json && json.TryGetValue<bool>(out var b))
        {
            value = b;
            return true;
        }
        value = false;
        return false;
    }

    private static bool TryGetInt(JsonObject obj, string name, out int value)
    {
        if (FindProperty(obj, name) is JsonValue json && json.TryGetValue<int>(out var i))
        {
            value = i;
            return true;
        }
        value = 0;
        return false;
    }
}

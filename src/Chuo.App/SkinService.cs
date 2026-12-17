using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using Chuo.Core;
using Chuo.Core.Skins;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Chuo.App;

/// <summary>
/// 設定で選んだスキンを読み、変わったら知らせる（設計 8.1）。設定を変えたときと、スキンのフォルダのファイルを
/// 保存したときに読み直す。読めないスキンは、ログに書いて OS のライト／ダークに従う。
/// </summary>
public sealed class SkinService : IDisposable
{
    /// <summary>保存が続いても読み直しが1回で済むよう、落ち着いてから読む。</summary>
    private static readonly TimeSpan ReloadDelay = TimeSpan.FromMilliseconds(300);

    private readonly IOptionsMonitor<ChuoSettings> _settings;
    private readonly ILogger<SkinService> _logger;
    private readonly IDisposable? _settingsChange;
    private readonly Timer _reloadTimer;
    private FileSystemWatcher? _watcher;
    private string _id;
    private string[] _watchedDirectories = [];

    public SkinService(IOptionsMonitor<ChuoSettings> settings, ILogger<SkinService> logger)
    {
        _settings = settings;
        _logger = logger;
        _id = settings.CurrentValue.Skin;
        LightFallback = LoadOrBuiltIn(SkinCatalog.Light, SkinBase.Light);
        DarkFallback = LoadOrBuiltIn(SkinCatalog.Dark, SkinBase.Dark);
        Current = Load(_id);
        UpdateWatchedDirectories(skinChanged: true);
        _reloadTimer = new Timer(_ => Dispatcher.UIThread.Post(Reload));
        _settingsChange = settings.OnChange(s =>
        {
            if (s.Skin != _id)
            {
                _reloadTimer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
            }
        });
        WatchDirectory();
    }

    public SkinCatalog Catalog { get; } = new(ChuoPaths.SkinDirectory, ChuoPaths.BundledSkinDirectory);

    /// <summary>今のスキン。null なら OS のライト／ダークに従う。</summary>
    public Skin? Current { get; private set; }

    /// <summary>OS に従うときにライト側で使うスキン（<c>skins/base</c> や <c>skins/light</c> の上書きを含む）。</summary>
    public Skin LightFallback { get; private set; }

    /// <summary>OS に従うときにダーク側で使うスキン（<c>skins/base</c> や <c>skins/dark</c> の上書きを含む）。</summary>
    public Skin DarkFallback { get; private set; }

    /// <summary>スキンが変わった。UI スレッドで呼ぶ。</summary>
    public event Action? Changed;

    /// <summary>アプリ全体（設定画面を含む）のライト／ダークを、スキンに合わせる。UI スレッドで呼ぶ。</summary>
    public void ApplyThemeVariant()
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = Current?.Base switch
            {
                SkinBase.Light => ThemeVariant.Light,
                SkinBase.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }

    /// <summary>スキンのフォルダを開く。スキーマを書き出し、空なら作り方が分かるよう見本も置く。</summary>
    public string EnsureDirectory()
    {
        var directory = Catalog.EnsureDirectory();
        WatchDirectory();
        return directory;
    }

    private void Reload()
    {
        var nextId = _settings.CurrentValue.Skin;
        var skinChanged = !nextId.Equals(_id, StringComparison.OrdinalIgnoreCase);
        _id = nextId;
        LightFallback = LoadOrBuiltIn(SkinCatalog.Light, SkinBase.Light);
        DarkFallback = LoadOrBuiltIn(SkinCatalog.Dark, SkinBase.Dark);
        Current = Load(_id);
        UpdateWatchedDirectories(skinChanged);
        ApplyThemeVariant();
        Changed?.Invoke();
    }

    private void UpdateWatchedDirectories(bool skinChanged)
    {
        // 編集中の一時的な構文エラーで読み込みに失敗したときは、親スキンの監視対象を落とさない
        if (_id.Length > 0 && Current is null && !skinChanged && _watchedDirectories.Length > 0)
        {
            return;
        }
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(Catalog.Directory, SkinCatalog.Base),
        };
        if (_id.Length == 0)
        {
            foreach (var dir in LightFallback.SourceDirectories)
            {
                directories.Add(dir);
            }
            foreach (var dir in DarkFallback.SourceDirectories)
            {
                directories.Add(dir);
            }
        }
        else
        {
            directories.Add(Path.Combine(Catalog.Directory, _id));
            if (Current is not null)
            {
                foreach (var dir in Current.SourceDirectories)
                {
                    directories.Add(dir);
                }
            }
        }
        _watchedDirectories = [.. directories];
    }

    private Skin LoadOrBuiltIn(string id, SkinBase fallback) => Load(id) ?? SkinCatalog.BuiltIn(fallback);

    private bool IsWatchedPath(string fullPath)
    {
        foreach (var dir in _watchedDirectories)
        {
            if (fullPath.Equals(dir, StringComparison.OrdinalIgnoreCase)
                || fullPath.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private Skin? Load(string id)
    {
        try
        {
            return Catalog.Load(id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "スキン {Skin} を読めなかった。OS のライト／ダークに従う", id);
            return null;
        }
    }

    /// <summary>スキンのフォルダがあれば、中のファイルの変更を監視する。今のスキンと継承元のいずれかが変わったら読み直す。</summary>
    private void WatchDirectory()
    {
        if (_watcher is not null || !Directory.Exists(Catalog.Directory))
        {
            return;
        }
        try
        {
            _watcher = new FileSystemWatcher(Catalog.Directory) { IncludeSubdirectories = true };
            FileSystemEventHandler changed = (_, e) =>
            {
                if (IsWatchedPath(e.FullPath))
                {
                    _reloadTimer.Change(ReloadDelay, Timeout.InfiniteTimeSpan);
                }
            };
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Deleted += changed;
            _watcher.Renamed += (s, e) => changed(s, e);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "スキンのフォルダを監視できない");
        }
    }

    public void Dispose()
    {
        _settingsChange?.Dispose();
        _watcher?.Dispose();
        _reloadTimer.Dispose();
    }
}

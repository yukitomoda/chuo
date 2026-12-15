namespace Chuo.Abstractions;

/// <summary>OS の機能でファイルや URL を開く。プラグインはコンストラクタで受け取れる。</summary>
public interface IShell
{
    /// <summary>ファイル、フォルダ、URL を既定のアプリで開く。</summary>
    void Open(string target);

    /// <summary>ファイルやフォルダを、それを含むフォルダで表示する。</summary>
    void ShowInFolder(string path);

    /// <summary>
    /// 管理者として実行する（Windows のみ。ほかの OS では <see cref="NotSupportedException"/>）。
    /// ユーザーが UAC の確認を取り消したときは、何もせずに戻る。
    /// </summary>
    void RunAsAdministrator(string path);
}

/// <summary>クリップボード。プラグインはコンストラクタで受け取れる。</summary>
public interface IClipboard
{
    Task<string?> GetTextAsync(CancellationToken cancellationToken = default);

    Task SetTextAsync(string text, CancellationToken cancellationToken = default);
}

/// <summary>ランチャーのウィンドウの操作。プラグインはコンストラクタで受け取れる。</summary>
public interface ILauncher
{
    /// <summary>ランチャーを表示する。<paramref name="query"/> を指定すると入力欄に入れる。</summary>
    void Show(string? query = null);

    void Hide();
}

/// <summary>ユーザーへの通知を出す。プラグインはコンストラクタで受け取れる。</summary>
public interface INotifier
{
    /// <summary>通知を画面に表示する。どのスレッドから呼んでもよい。</summary>
    void Show(Notification notification);
}

/// <summary>通知の内容。</summary>
/// <param name="Title">見出し。</param>
/// <param name="Message">本文。</param>
/// <param name="Actions">閉じるボタンの横に並べる操作（スヌーズなど）。押すと操作を実行して通知を閉じる。</param>
/// <param name="PlaySound">通知音を鳴らすか。</param>
/// <param name="Input">通知内に設ける入力欄（スヌーズ時間の指定など）。省略すると表示しない。</param>
public sealed record Notification(
    string Title,
    string? Message = null,
    IReadOnlyList<NotificationAction>? Actions = null,
    bool PlaySound = true,
    NotificationInput? Input = null)
{
    /// <summary>ホスト API 1.4 の4引数呼び出しとのバイナリ互換を保つコンストラクタ。</summary>
    public Notification(
        string Title,
        string? Message,
        IReadOnlyList<NotificationAction>? Actions,
        bool PlaySound)
        : this(Title, Message, Actions, PlaySound, null)
    {
    }
}

/// <summary>通知のボタン。</summary>
public sealed record NotificationAction(string Label, Action Execute);

/// <summary>通知ウィンドウ内の入力欄。</summary>
/// <param name="Placeholder">空のときに表示する入力例。</param>
/// <param name="SubmitLabel">実行ボタンの表示名。</param>
/// <param name="Submit">入力を確定したときに呼ばれる。<c>null</c> を返すと通知を閉じ、文字列を返すとエラーとして表示して開いたままにする。</param>
/// <param name="Preview">入力中に下へ表示するプレビュー。省略可。第2要素が <c>true</c> のときエラー色で表示する。</param>
public sealed record NotificationInput(
    string Placeholder,
    string SubmitLabel,
    Func<string, string?> Submit,
    Func<string, (string? Text, bool IsError)>? Preview = null);

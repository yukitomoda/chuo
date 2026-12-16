namespace Chuo.Abstractions;

/// <summary>ホスト API のバージョン。<c>plugin.json</c> の <c>hostApi</c> と照合する。</summary>
public static class HostApi
{
    /// <summary>現在のホスト API のバージョン。互換性のない変更をしたらメジャーを、API を足したらマイナーを上げる。
    /// 1.1：<see cref="IShell.RunAsAdministrator"/>、<see cref="ItemAction.Kind"/>。
    /// 1.2：<see cref="ResultItem.Completion"/>。
    /// 1.3：プロバイダの属性の <c>Title</c>。
    /// 1.4：<see cref="INotifier"/>。
    /// 1.5：<see cref="PortableAttribute"/>、<see cref="NonPortableAttribute"/>。
    /// 1.6：<see cref="NotificationInput"/>。</summary>
    public static readonly Version Version = new(1, 6);
}

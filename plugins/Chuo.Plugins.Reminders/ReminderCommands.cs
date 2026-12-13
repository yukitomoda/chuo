using Chuo.Abstractions;
using Microsoft.Extensions.Options;

namespace Chuo.Plugins.Reminders;

/// <summary>
/// リマインダーの登録と一覧（キーワード <c>remind</c>）。
/// <para>
/// <c>remind {スケジュール指定} {名前}</c> で登録し、入力中に具体的なリマインド日時をリアルタイムに表示する。
/// キーワードだけのときは、登録済みのリマインダーを日時順に表示する。
/// </para>
/// </summary>
[LiveQueryProvider(Keyword = "remind")]
public sealed class ReminderCommands(
    ReminderStore store, IOptionsMonitor<ReminderOptions> options, TimeProvider time) : ILiveQueryProvider
{
    private const string DefaultTitle = "リマインダー";

    public ValueTask<IReadOnlyList<ResultItem>> QueryAsync(Query query, CancellationToken cancellationToken)
    {
        var prefix = query.Keyword + " ";
        var text = query.Text.TrimStart();
        var now = time.GetLocalNow();

        if (text.Length == 0)
        {
            return ValueTask.FromResult(ListItems(prefix, now));
        }

        var (scheduleText, explicitNotify, name) = SplitInput(text);
        var currentOptions = options.CurrentValue;
        var parsedEvent = ScheduleParser.Parse(scheduleText, now.DateTime, currentOptions.ToDefaults());
        if (!parsedEvent.IsSuccess)
        {
            return ValueTask.FromResult(ErrorItem(parsedEvent.Error!));
        }

        var eventLocal = parsedEvent.Value!.Value;
        var notifyExpression = explicitNotify ?? currentOptions.DefaultNotifyOffset;
        var parsedNotify = ScheduleParser.ApplyNotifyOffset(eventLocal, now.DateTime, notifyExpression, allowEmpty: explicitNotify is null);
        if (!parsedNotify.IsSuccess)
        {
            var message = explicitNotify is null && parsedNotify.Error != "通知時刻が過去になります"
                ? $"既定の通知時期の設定が正しくありません: {parsedNotify.Error}"
                : parsedNotify.Error!;
            return ValueTask.FromResult(ErrorItem(message));
        }

        var notifyLocal = parsedNotify.Value!.Value;
        var eventAt = new DateTimeOffset(eventLocal, time.LocalTimeZone.GetUtcOffset(eventLocal));
        var remindAt = new DateTimeOffset(notifyLocal, time.LocalTimeZone.GetUtcOffset(notifyLocal));
        var title = name.Length > 0 ? name : DefaultTitle;
        IReadOnlyList<ResultItem> addItem =
        [
            new ResultItem
            {
                Id = "add",
                Title = ReminderFormat.FormatScheduleSummary(eventAt, remindAt, now, time.LocalTimeZone),
                Subtitle = $"{title} ・ Enter で登録",
                Actions =
                [
                    new ItemAction("登録", _ =>
                    {
                        store.Add(title, remindAt, eventAt);
                        return ValueTask.FromResult(ActionResult.Close);
                    }),
                ],
            },
        ];
        return ValueTask.FromResult(addItem);
    }

    private static IReadOnlyList<ResultItem> ErrorItem(string message) =>
    [
        new ResultItem
        {
            Id = "error",
            Title = message,
            Subtitle = "例: 12h30 / 12h30 @-3m / +30m @0m / +1d;9h",
        },
    ];

    private IReadOnlyList<ResultItem> ListItems(string prefix, DateTimeOffset now)
    {
        var entries = store.List();
        if (entries.Count == 0)
        {
            return
            [
                new ResultItem
                {
                    Id = "empty",
                    Title = "リマインダーはない",
                    Subtitle = "例: remind 12h30 会議 / remind 12h30 @-10m 準備 / remind +30m @0m 確認",
                },
            ];
        }

        return
        [
            .. entries.Select(entry => new ResultItem
            {
                Id = "item:" + entry.Id,
                Title = ReminderFormat.FormatScheduleSummary(entry.EffectiveEventAt, entry.RemindAt, now, time.LocalTimeZone),
                Subtitle = $"{entry.Title} ・ Ctrl+Enter で削除",
                Actions =
                [
                    ItemAction.CopyText(entry.Title, "名前をコピー"),
                    new ItemAction("削除", _ =>
                    {
                        store.Remove(entry.Id);
                        return ValueTask.FromResult(ActionResult.SetQuery(prefix));
                    }),
                ],
            }),
        ];
    }

    private static (string Schedule, string? ExplicitNotify, string Name) SplitInput(string text)
    {
        var (first, rest) = SplitFirstToken(text);
        var at = first.IndexOf('@');
        if (at >= 0)
        {
            return (first[..at], first[(at + 1)..], rest);
        }
        if (rest.StartsWith('@'))
        {
            var (notifyToken, name) = SplitFirstToken(rest);
            return (first, notifyToken[1..], name);
        }
        return (first, null, rest);
    }

    private static (string First, string Remainder) SplitFirstToken(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return (text[..i], text[(i + 1)..].TrimStart());
            }
        }
        return (text, "");
    }
}

/// <summary>リマインダーの日時と残り時間の表示を整える。</summary>
internal static class ReminderFormat
{
    private static readonly string[] DayNames = ["日", "月", "火", "水", "木", "金", "土"];

    public static string FormatDateTime(DateTimeOffset target, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(target, timeZone);
        var dow = DayNames[(int)local.DayOfWeek];
        return $"{local:yyyy/MM/dd} ({dow}) {local:HH:mm}";
    }

    /// <summary>予定時刻と通知時刻（差があるときのみ明示）と通知までの残り時間を1行にまとめる。</summary>
    public static string FormatScheduleSummary(DateTimeOffset eventAt, DateTimeOffset remindAt, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        var eventText = FormatDateTime(eventAt, timeZone);
        var remaining = FormatRemaining(remindAt, now);
        if (eventAt == remindAt)
        {
            return $"{eventText}（{remaining}）";
        }
        var localEvent = TimeZoneInfo.ConvertTime(eventAt, timeZone);
        var localRemind = TimeZoneInfo.ConvertTime(remindAt, timeZone);
        var notifyText = localEvent.Date == localRemind.Date
            ? $"{localRemind:HH:mm}"
            : $"{localRemind:MM/dd HH:mm}";
        return $"{eventText}（通知 {notifyText} ・ {remaining}）";
    }

    public static string FormatRemaining(DateTimeOffset target, DateTimeOffset now)
    {
        var diff = target - now;
        if (diff <= TimeSpan.Zero)
        {
            return "まもなく";
        }
        var totalMinutes = (int)Math.Ceiling(diff.TotalMinutes);
        if (totalMinutes < 60)
        {
            return $"あと {totalMinutes}分";
        }
        var totalHours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        if (totalHours < 24)
        {
            return minutes == 0 ? $"あと {totalHours}時間" : $"あと {totalHours}時間{minutes}分";
        }
        var days = totalHours / 24;
        var hours = totalHours % 24;
        return hours == 0 ? $"あと {days}日" : $"あと {days}日{hours}時間";
    }
}

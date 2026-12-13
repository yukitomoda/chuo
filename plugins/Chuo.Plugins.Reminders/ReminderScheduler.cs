using Chuo.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Chuo.Plugins.Reminders;

/// <summary>
/// 登録されたリマインダーの時刻を監視し、時刻になったら通知を出す。
/// PC のスリープや終了中に時刻を過ぎたものも、起動・復帰時にそのまま通知する。
/// </summary>
public sealed class ReminderScheduler(
    ReminderStore store, INotifier notifier, IOptionsMonitor<ReminderOptions> options,
    TimeProvider time, ILogger<ReminderScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(PollInterval, time);
            do
            {
                FireDue();
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal void FireDue()
    {
        var now = time.GetLocalNow();
        if (store.PeekNextDue() is not { } next || next > now)
        {
            return;
        }

        IReadOnlyList<ReminderEntry> due;
        try
        {
            due = store.TakeDue(now);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "リマインダーの読み書きに失敗した");
            return;
        }

        var playSound = options.CurrentValue.PlaySound;
        foreach (var entry in due)
        {
            var eventAt = entry.EffectiveEventAt;
            var message = FormatNotificationMessage(entry, eventAt, now);

            NotificationAction[] actions =
            [
                new("+5分", () => Snooze(entry.Title, TimeSpan.FromMinutes(5))),
                new("+15分", () => Snooze(entry.Title, TimeSpan.FromMinutes(15))),
            ];
            var input = new NotificationInput(
                Placeholder: "再通知（例: 10、30m、1h）",
                SubmitLabel: "再通知",
                Submit: text => SubmitSnooze(entry.Title, text),
                Preview: PreviewSnooze);

            logger.LogInformation("リマインダー「{Title}」（予定 {EventAt}、通知 {RemindAt}）を通知する", entry.Title, eventAt, entry.RemindAt);
            notifier.Show(new Notification(entry.Title, message, actions, playSound, input));
        }
    }

    private string FormatNotificationMessage(ReminderEntry entry, DateTimeOffset eventAt, DateTimeOffset now)
    {
        var localNow = TimeZoneInfo.ConvertTime(now, time.LocalTimeZone);
        var localEvent = TimeZoneInfo.ConvertTime(eventAt, time.LocalTimeZone);
        var overdue = now - entry.RemindAt >= TimeSpan.FromMinutes(2);

        if (eventAt != entry.RemindAt)
        {
            var eventLabel = localEvent.Date == localNow.Date
                ? $"{localEvent:HH:mm}"
                : ReminderFormat.FormatDateTime(eventAt, time.LocalTimeZone);
            if (overdue)
            {
                return $"{eventLabel} の予定（通知時刻を過ぎています）";
            }
            return eventAt > now
                ? $"{eventLabel} の予定（{ReminderFormat.FormatRemaining(eventAt, now)}）"
                : $"{eventLabel} の予定";
        }

        return overdue
            ? $"{ReminderFormat.FormatDateTime(entry.RemindAt, time.LocalTimeZone)} のリマインダー（予定時刻を過ぎています）"
            : $"{localEvent:HH:mm} のリマインダー";
    }

    private (string? Text, bool IsError) PreviewSnooze(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, false);
        }
        var parsed = ScheduleParser.ParseDuration(text);
        if (!parsed.IsSuccess)
        {
            return (parsed.Error, true);
        }
        var now = time.GetLocalNow();
        var next = now + parsed.Value!.Value;
        var nowLocal = TimeZoneInfo.ConvertTime(now, time.LocalTimeZone);
        var nextLocal = TimeZoneInfo.ConvertTime(next, time.LocalTimeZone);
        var formatted = nextLocal.Date == nowLocal.Date
            ? $"{nextLocal:HH:mm}"
            : ReminderFormat.FormatDateTime(next, time.LocalTimeZone);
        return ($"{formatted} に再通知", false);
    }

    private string? SubmitSnooze(string title, string text)
    {
        var parsed = ScheduleParser.ParseDuration(text);
        if (!parsed.IsSuccess)
        {
            return parsed.Error;
        }
        Snooze(title, parsed.Value!.Value);
        return null;
    }

    private void Snooze(string title, TimeSpan delay)
    {
        var next = time.GetLocalNow() + delay;
        store.Add(title, next);
        logger.LogInformation("リマインダー「{Title}」を {Minutes} 分スヌーズした（{Next}）", title, (int)delay.TotalMinutes, next);
    }
}

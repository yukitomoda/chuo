namespace Chuo.Plugins.Reminders;

/// <summary>省略した単位を補う既定の値（既定：1月/1日/9時/0分）。</summary>
public readonly record struct ScheduleDefaults(int Month = 1, int Day = 1, int Hour = 9, int Minute = 0);

/// <summary>スケジュール指定の解釈結果。</summary>
public readonly record struct ScheduleParseResult(DateTime? Value, string? Error)
{
    public bool IsSuccess => Value is not null;
}

/// <summary>経過時間の解釈結果。</summary>
public readonly record struct DurationParseResult(TimeSpan? Value, string? Error)
{
    public bool IsSuccess => Value is not null;
}

/// <summary>
/// リマインダーのスケジュール指定を解釈する（設計 7.2）。
/// <para>
/// <c>+</c>/<c>-</c> なしは現在時刻から見て次の日時、<c>+</c> は加算、<c>-</c> は減算を表す。
/// <c>;</c> で分割したり、途中に <c>+</c>/<c>-</c> を続けたりして左から順に適用できる（例：<c>+1d;11h30m</c>、<c>13-3m</c>）。
/// 単位は <c>y</c>（年）、<c>M</c>（月）、<c>d</c>（日）、<c>h</c>（時）、<c>m</c>（分）と曜日（<c>Mon</c>〜<c>Sun</c>）。
/// </para>
/// </summary>
public static class ScheduleParser
{
    private enum Unit
    {
        Year = 0,
        Month = 1,
        Day = 2,
        Hour = 3,
        Minute = 4,
    }

    private sealed class Segment
    {
        /// <summary>0: 絶対指定、+1: 相対加算（+）、-1: 相対減算（-）。</summary>
        public int RelativeSign { get; init; }
        public bool IsRelative => RelativeSign != 0;
        public DayOfWeek? Weekday { get; set; }
        public int? Year { get; set; }
        public int? Month { get; set; }
        public int? Day { get; set; }
        public int? Hour { get; set; }
        public int? Minute { get; set; }

        public int HighestRank =>
            Year.HasValue ? 0
            : Month.HasValue ? 1
            : Day.HasValue || Weekday.HasValue ? 2
            : Hour.HasValue ? 3
            : 4;

        public int LowestRank =>
            Minute.HasValue ? 4
            : Hour.HasValue ? 3
            : Day.HasValue || Weekday.HasValue ? 2
            : Month.HasValue ? 1
            : 0;
    }

    private static readonly (string Name, DayOfWeek Day)[] Weekdays =
    [
        ("monday", DayOfWeek.Monday),
        ("tuesday", DayOfWeek.Tuesday),
        ("wednesday", DayOfWeek.Wednesday),
        ("thursday", DayOfWeek.Thursday),
        ("friday", DayOfWeek.Friday),
        ("saturday", DayOfWeek.Saturday),
        ("sunday", DayOfWeek.Sunday),
        ("mon", DayOfWeek.Monday),
        ("tue", DayOfWeek.Tuesday),
        ("wed", DayOfWeek.Wednesday),
        ("thu", DayOfWeek.Thursday),
        ("fri", DayOfWeek.Friday),
        ("sat", DayOfWeek.Saturday),
        ("sun", DayOfWeek.Sunday),
    ];

    public static ScheduleParseResult Parse(string expression, DateTime now, ScheduleDefaults defaults)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return Fail("日時を指定してください");
        }

        var rawParts = expression.Split(';');
        var segments = new List<Segment>(rawParts.Length);
        foreach (var part in rawParts)
        {
            if (part.Length == 0)
            {
                return Fail("日時の書式が正しくありません");
            }
            foreach (var raw in SplitBySign(part))
            {
                var (seg, error) = ParseSegment(raw);
                if (error is not null)
                {
                    return Fail(error);
                }
                segments.Add(seg!);
            }
        }

        // 連続する絶対指定で、後ろの単位が前より細かいもの（Mon;14h や 1d;11h30m など）は1つにまとめて、
        // Mon14h と Mon;14h が同じ結果になるようにする
        var merged = new List<Segment>(segments.Count);
        foreach (var seg in segments)
        {
            if (merged.Count > 0 && CanMerge(merged[^1], seg))
            {
                MergeInto(merged[^1], seg);
            }
            else
            {
                merged.Add(seg);
            }
        }

        // 最小単位は1分
        var baseNow = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);
        var current = baseNow;
        var anchored = false;
        var timeSpecified = false;

        foreach (var seg in merged)
        {
            var next = seg.IsRelative
                ? ApplyRelative(current, seg, defaults, timeSpecified)
                : ApplyAbsolute(current, baseNow, seg, defaults, anchored);
            if (!next.IsSuccess)
            {
                return next;
            }
            current = next.Value!.Value;
            anchored = true;
            if (!seg.IsRelative || seg.Hour.HasValue || seg.Minute.HasValue)
            {
                timeSpecified = true;
            }
        }

        if (current <= baseNow)
        {
            return Fail("過去の日時は指定できません");
        }
        return new ScheduleParseResult(current, null);
    }

    /// <summary>
    /// スヌーズなど「今からどれくらい後か」を表す経過時間を解釈する。
    /// <para>
    /// 単位は <c>d</c>（日）、<c>h</c>（時間）、<c>m</c>（分）。先頭の <c>+</c> は省略できる。
    /// 単位を完全に省いた数値は分とみなし（例：<c>10</c> → 10分）、直前に単位があればその次の単位とみなす（例：<c>1h30</c> → 1時間30分）。
    /// </para>
    /// </summary>
    public static DurationParseResult ParseDuration(string expression)
    {
        var raw = expression.Trim();
        if (raw.Length == 0)
        {
            return new(null, "時間を入力してください");
        }

        var index = 0;
        if (raw[0] == '+')
        {
            index = 1;
            if (index >= raw.Length)
            {
                return new(null, "+ の後ろに時間を指定してください");
            }
        }
        else if (raw[0] == '-')
        {
            return new(null, "1分以上の時間を指定してください");
        }

        const long MaxTotalMinutes = 3650L * 24 * 60;
        long totalMinutes = 0;
        var hasDay = false;
        var hasHour = false;
        var hasMinute = false;
        Unit? lastUnit = null;

        while (index < raw.Length)
        {
            if (!char.IsAsciiDigit(raw[index]))
            {
                return new(null, "時間の書式が正しくありません（例: 10、30m、1h）");
            }

            var start = index;
            while (index < raw.Length && char.IsAsciiDigit(raw[index]))
            {
                index++;
            }
            if (!int.TryParse(raw.AsSpan(start, index - start), out var value))
            {
                return new(null, "数値が大きすぎます");
            }

            Unit unit;
            if (index < raw.Length)
            {
                unit = raw[index] switch
                {
                    'd' or 'D' => Unit.Day,
                    'h' or 'H' => Unit.Hour,
                    'm' => Unit.Minute,
                    _ => (Unit)(-1),
                };
                if ((int)unit < 0)
                {
                    return new(null, $"不明な単位 '{raw[index]}'（d・h・m を指定してください）");
                }
                index++;
            }
            else if (lastUnit is null)
            {
                unit = Unit.Minute;
            }
            else if (lastUnit.Value < Unit.Minute)
            {
                unit = lastUnit.Value + 1;
            }
            else
            {
                return new(null, "分の後ろで単位は省略できません");
            }

            switch (unit)
            {
                case Unit.Day:
                    if (hasDay) return new(null, "同じ単位が重複しています");
                    hasDay = true;
                    totalMinutes += value * 1440L;
                    break;
                case Unit.Hour:
                    if (hasHour) return new(null, "同じ単位が重複しています");
                    hasHour = true;
                    totalMinutes += value * 60L;
                    break;
                case Unit.Minute:
                    if (hasMinute) return new(null, "同じ単位が重複しています");
                    hasMinute = true;
                    totalMinutes += value;
                    break;
            }

            if (totalMinutes > MaxTotalMinutes)
            {
                return new(null, "時間が大きすぎます");
            }
            lastUnit = unit;
        }

        if (totalMinutes <= 0)
        {
            return new(null, "1分以上の時間を指定してください");
        }
        return new(TimeSpan.FromMinutes(totalMinutes), null);
    }

    /// <summary>
    /// 予定時刻 <paramref name="eventTime"/> に、相対時間の通知時期（例：<c>-3m</c>、<c>-1h30m</c>、<c>0m</c>、<c>+5m</c>）を適用して通知時刻を求める。
    /// 結果が現在時刻以前になる場合はエラーを返す。
    /// </summary>
    public static ScheduleParseResult ApplyNotifyOffset(
        DateTime eventTime, DateTime now, string? offsetExpression, bool allowEmpty = true)
    {
        var baseNow = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);
        var trimmed = offsetExpression?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            if (!allowEmpty)
            {
                return Fail("@ の後ろに通知時期を指定してください（例: @-3m, @0m）");
            }
            return eventTime <= baseNow
                ? Fail("通知時刻が過去になります")
                : new ScheduleParseResult(eventTime, null);
        }

        var rawParts = trimmed.Split(';');
        var segments = new List<Segment>(rawParts.Length);
        foreach (var part in rawParts)
        {
            if (part.Length == 0)
            {
                return Fail("通知時期の書式が正しくありません（例: -3m, 0m）");
            }
            foreach (var raw in SplitBySign(part))
            {
                var (seg, error) = ParseSegment(raw);
                if (error is not null)
                {
                    return Fail(error);
                }
                if (seg!.Weekday.HasValue)
                {
                    return Fail("通知時期に曜日は指定できません");
                }
                if (!seg.IsRelative && !IsAllZero(seg))
                {
                    return Fail("通知時期は -3m や 0m のように相対時間で指定してください");
                }
                segments.Add(seg);
            }
        }

        var current = eventTime;
        foreach (var seg in segments)
        {
            if (!seg.IsRelative)
            {
                continue;
            }
            var next = ApplyRelative(current, seg, default, timeSpecified: true);
            if (!next.IsSuccess)
            {
                return next;
            }
            current = next.Value!.Value;
        }

        if (current <= baseNow)
        {
            return Fail("通知時刻が過去になります");
        }
        return new ScheduleParseResult(current, null);
    }

    private static bool IsAllZero(Segment seg) =>
        (seg.Year ?? 0) == 0 && (seg.Month ?? 0) == 0 && (seg.Day ?? 0) == 0
        && (seg.Hour ?? 0) == 0 && (seg.Minute ?? 0) == 0;
    private static bool CanMerge(Segment prev, Segment next) =>
        !prev.IsRelative && !next.IsRelative && next.Weekday is null && next.HighestRank > prev.LowestRank;

    private static void MergeInto(Segment target, Segment source)
    {
        target.Year ??= source.Year;
        target.Month ??= source.Month;
        target.Day ??= source.Day;
        target.Hour ??= source.Hour;
        target.Minute ??= source.Minute;
    }

    /// <summary>セグメントの途中に現れる <c>+</c>/<c>-</c> の位置で分割する（例：<c>13-3m</c> → <c>13</c>, <c>-3m</c>）。</summary>
    private static IEnumerable<string> SplitBySign(string part)
    {
        var start = 0;
        for (var i = 1; i < part.Length; i++)
        {
            if (part[i] is '+' or '-')
            {
                yield return part[start..i];
                start = i;
            }
        }
        yield return part[start..];
    }

    private static (Segment? Segment, string? Error) ParseSegment(string raw)
    {
        var index = 0;
        var relativeSign = 0;
        if (raw[0] is '+' or '-')
        {
            var signChar = raw[0];
            relativeSign = signChar == '+' ? 1 : -1;
            index = 1;
            if (index >= raw.Length)
            {
                return (null, $"{signChar} の後ろに値を指定してください");
            }
        }

        var segment = new Segment { RelativeSign = relativeSign };

        // 先頭が英字なら曜日を試す
        if (char.IsAsciiLetter(raw[index]))
        {
            if (TryMatchWeekday(raw, index, out var dow, out var nextIndex))
            {
                if (relativeSign != 0)
                {
                    return (null, $"曜日に {(relativeSign > 0 ? '+' : '-')} は指定できません");
                }
                segment.Weekday = dow;
                index = nextIndex;
            }
            else
            {
                return (null, "日時の書式が正しくありません");
            }
        }

        Unit? lastUnit = null;
        var hasTerm = false;

        while (index < raw.Length)
        {
            if (!char.IsAsciiDigit(raw[index]))
            {
                return (null, "日時の書式が正しくありません");
            }
            var start = index;
            while (index < raw.Length && char.IsAsciiDigit(raw[index]))
            {
                index++;
            }
            if (!int.TryParse(raw.AsSpan(start, index - start), out var value))
            {
                return (null, "数値が大きすぎます");
            }

            Unit unit;
            if (index < raw.Length)
            {
                if (!TryParseUnit(raw[index], out unit))
                {
                    return (null, $"不明な単位 '{raw[index]}'");
                }
                index++;
            }
            else
            {
                // 単位を省略した場合：先頭なら時、直前に単位があればその次の単位（y→M→d→h→m）
                if (lastUnit is null)
                {
                    unit = Unit.Hour;
                }
                else if (lastUnit.Value < Unit.Minute)
                {
                    unit = lastUnit.Value + 1;
                }
                else
                {
                    return (null, "分の後ろで単位は省略できません");
                }
            }

            if (segment.Weekday.HasValue && unit < Unit.Hour)
            {
                return (null, "曜日と一緒に年・月・日は指定できません");
            }

            if (!TrySetUnit(segment, unit, value))
            {
                return (null, "同じ単位が重複しています");
            }
            lastUnit = unit;
            hasTerm = true;
        }

        if (!segment.Weekday.HasValue && !hasTerm)
        {
            return (null, "日時の書式が正しくありません");
        }
        return (segment, null);
    }

    private static bool TryMatchWeekday(string raw, int index, out DayOfWeek day, out int nextIndex)
    {
        var span = raw.AsSpan(index);
        foreach (var (name, dow) in Weekdays)
        {
            if (span.StartsWith(name, StringComparison.OrdinalIgnoreCase)
                && (span.Length == name.Length || !char.IsAsciiLetter(span[name.Length])))
            {
                day = dow;
                nextIndex = index + name.Length;
                return true;
            }
        }
        day = default;
        nextIndex = index;
        return false;
    }

    /// <summary>月（M）と分（m）のみ大文字・小文字を区別する。</summary>
    private static bool TryParseUnit(char ch, out Unit unit)
    {
        switch (ch)
        {
            case 'y' or 'Y':
                unit = Unit.Year;
                return true;
            case 'M':
                unit = Unit.Month;
                return true;
            case 'd' or 'D':
                unit = Unit.Day;
                return true;
            case 'h' or 'H':
                unit = Unit.Hour;
                return true;
            case 'm':
                unit = Unit.Minute;
                return true;
            default:
                unit = default;
                return false;
        }
    }

    private static bool TrySetUnit(Segment segment, Unit unit, int value)
    {
        switch (unit)
        {
            case Unit.Year:
                if (segment.Year.HasValue) return false;
                segment.Year = value;
                return true;
            case Unit.Month:
                if (segment.Month.HasValue) return false;
                segment.Month = value;
                return true;
            case Unit.Day:
                if (segment.Day.HasValue) return false;
                segment.Day = value;
                return true;
            case Unit.Hour:
                if (segment.Hour.HasValue) return false;
                segment.Hour = value;
                return true;
            case Unit.Minute:
                if (segment.Minute.HasValue) return false;
                segment.Minute = value;
                return true;
            default:
                return false;
        }
    }

    private static ScheduleParseResult ApplyRelative(
        DateTime current, Segment seg, ScheduleDefaults defaults, bool timeSpecified)
    {
        var sign = (long)seg.RelativeSign;
        var hasDate = seg.Year.HasValue || seg.Month.HasValue || seg.Day.HasValue;
        var hasTime = seg.Hour.HasValue || seg.Minute.HasValue;

        var year = current.Year;
        var month = current.Month;
        var day = current.Day;

        // 年や月の加減算は日を変更しない。結果の日が存在しない（例：1月31日 + 1M → 2月31日）ならエラーにする
        if (seg.Year.HasValue || seg.Month.HasValue)
        {
            var totalMonths = (long)year * 12 + (month - 1) + sign * ((seg.Year ?? 0L) * 12 + (seg.Month ?? 0L));
            if (totalMonths < 12 || totalMonths >= 10000L * 12)
            {
                return Fail("年が範囲外です");
            }
            year = (int)(totalMonths / 12);
            month = (int)(totalMonths % 12) + 1;
            if (day > DateTime.DaysInMonth(year, month))
            {
                return Fail($"{year}年{month}月{day}日は存在しません");
            }
        }

        // 日付のみの相対指定（+1d、+3M、+1y など）は時刻に既定値を使う。時・分を含む相対指定や既に時刻が決まっているときはそのまま加減算する
        var hour = hasDate && !hasTime && !timeSpecified ? defaults.Hour : current.Hour;
        var minute = hasDate && !hasTime && !timeSpecified ? defaults.Minute : current.Minute;

        try
        {
            var dt = new DateTime(year, month, day, hour, minute, 0, current.Kind);
            if (seg.Day is { } d) dt = dt.AddDays(sign * d);
            if (seg.Hour is { } h) dt = dt.AddHours(sign * h);
            if (seg.Minute is { } m) dt = dt.AddMinutes(sign * m);
            return new ScheduleParseResult(dt, null);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Fail("日時が範囲外です");
        }
    }

    private static ScheduleParseResult ApplyAbsolute(
        DateTime current, DateTime baseNow, Segment seg, ScheduleDefaults defaults, bool anchored)
    {
        if (seg.Year is < 1 or > 9999) return Fail("年は 1〜9999 で指定してください");
        if (seg.Month is < 1 or > 12) return Fail("月は 1〜12 で指定してください");
        if (seg.Day is < 1 or > 31) return Fail("日は 1〜31 で指定してください");
        if (seg.Hour is < 0 or > 23) return Fail("時は 0〜23 で指定してください");
        if (seg.Minute is < 0 or > 59) return Fail("分は 0〜59 で指定してください");

        if (seg.Weekday is { } dow)
        {
            var hour = seg.Hour ?? defaults.Hour;
            var minute = seg.Minute ?? defaults.Minute;
            var startDate = anchored ? current.Date : baseNow.Date;
            var daysUntil = ((int)dow - (int)startDate.DayOfWeek + 7) % 7;
            var candidate = startDate.AddDays(daysUntil).AddHours(hour).AddMinutes(minute);
            if (!anchored && candidate <= baseNow)
            {
                candidate = candidate.AddDays(7);
            }
            return new ScheduleParseResult(candidate, null);
        }

        if (anchored)
        {
            // 前のセグメントで日時が決まっているときは、指定した最上位の単位から下を上書きし、省いた下位単位は既定値を使う
            var highest = seg.HighestRank;
            var y = seg.Year ?? current.Year;
            var mo = seg.Month ?? (highest < 1 ? defaults.Month : current.Month);
            var d = seg.Day ?? (highest < 2 ? defaults.Day : current.Day);
            var h = seg.Hour ?? (highest < 3 ? defaults.Hour : current.Hour);
            var mi = seg.Minute ?? (highest < 4 ? defaults.Minute : current.Minute);
            return CreateDate(y, mo, d, h, mi, current.Kind);
        }

        // 最初の絶対指定：「現在時刻から見て次の…」を求める
        if (seg.Year is { } year)
        {
            return CreateDate(
                year,
                seg.Month ?? defaults.Month,
                seg.Day ?? defaults.Day,
                seg.Hour ?? defaults.Hour,
                seg.Minute ?? defaults.Minute,
                baseNow.Kind);
        }

        if (seg.Month is { } month)
        {
            var d = seg.Day ?? defaults.Day;
            var h = seg.Hour ?? defaults.Hour;
            var mi = seg.Minute ?? defaults.Minute;
            var first = CreateDate(baseNow.Year, month, d, h, mi, baseNow.Kind);
            if (!first.IsSuccess || first.Value!.Value > baseNow)
            {
                return first;
            }
            return CreateDate(baseNow.Year + 1, month, d, h, mi, baseNow.Kind);
        }

        if (seg.Day is { } day)
        {
            var h = seg.Hour ?? defaults.Hour;
            var mi = seg.Minute ?? defaults.Minute;
            var first = CreateDate(baseNow.Year, baseNow.Month, day, h, mi, baseNow.Kind);
            if (!first.IsSuccess || first.Value!.Value > baseNow)
            {
                return first;
            }
            var (ny, nm) = baseNow.Month == 12 ? (baseNow.Year + 1, 1) : (baseNow.Year, baseNow.Month + 1);
            return CreateDate(ny, nm, day, h, mi, baseNow.Kind);
        }

        if (seg.Hour is { } absHour)
        {
            var mi = seg.Minute ?? defaults.Minute;
            var candidate = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, absHour, mi, 0, baseNow.Kind);
            if (candidate <= baseNow)
            {
                candidate = candidate.AddDays(1);
            }
            return new ScheduleParseResult(candidate, null);
        }

        var absMinute = seg.Minute!.Value;
        var minuteCandidate = new DateTime(baseNow.Year, baseNow.Month, baseNow.Day, baseNow.Hour, absMinute, 0, baseNow.Kind);
        if (minuteCandidate <= baseNow)
        {
            minuteCandidate = minuteCandidate.AddHours(1);
        }
        return new ScheduleParseResult(minuteCandidate, null);
    }

    private static ScheduleParseResult CreateDate(int year, int month, int day, int hour, int minute, DateTimeKind kind)
    {
        if (year is < 1 or > 9999)
        {
            return Fail("年が範囲外です");
        }
        if (day > DateTime.DaysInMonth(year, month))
        {
            return Fail($"{year}年{month}月{day}日は存在しません");
        }
        return new ScheduleParseResult(new DateTime(year, month, day, hour, minute, 0, kind), null);
    }

    private static ScheduleParseResult Fail(string message) => new(null, message);
}

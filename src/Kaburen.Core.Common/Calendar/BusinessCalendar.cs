namespace Kaburen.Core.Common.Calendar;

/// <summary>架空市場の営業日。土日だけを休みとし、祝日はない（設計書 9章 No.20）。</summary>
public static class BusinessCalendar
{
    public static bool IsBusinessDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    /// <summary>次の営業日を返す（指定した日は含めない）。</summary>
    public static DateOnly Next(DateOnly date)
    {
        do
        {
            date = date.AddDays(1);
        }
        while (!IsBusinessDay(date));

        return date;
    }

    /// <summary>指定した日の count 営業日後を返す。count が 0 なら同じ日を返す。</summary>
    public static DateOnly AddBusinessDays(DateOnly date, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        for (var i = 0; i < count; i++)
        {
            date = Next(date);
        }

        return date;
    }
}

namespace WaterReminder.App;

/// <summary>
/// 倒计时 → 水位比例的纯映射。水位只是「当前提醒周期已过去时间」的装饰性可视化，
/// 不代表饮水量/每日目标。范围限制在 [Low, High]，新周期低、临到期高。
/// </summary>
public static class WaterLevel
{
    /// <summary>新周期起点水位（可辨认但不误导的低水位）。</summary>
    public const double Low = 0.15;

    /// <summary>临到期水位（不到顶，避免溢出误导）。</summary>
    public const double High = 0.9;

    /// <summary>由间隔与剩余时间算水位。投影不可用（null）或非正间隔回退低水位，不显示伪造百分比。</summary>
    public static double FromCountdown(TimeSpan interval, TimeSpan? remaining)
    {
        if (remaining is not { } r || interval <= TimeSpan.Zero)
            return Low;

        var elapsed = 1.0 - Math.Clamp(r / interval, 0.0, 1.0);
        return Low + (High - Low) * elapsed;
    }
}

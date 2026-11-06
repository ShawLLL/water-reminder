namespace WaterReminder.App;

/// <summary>作息时间段门控：只在 [start, end) 内提醒。纯函数，App 的计时器每秒判定一次。</summary>
public static class ActiveHours
{
    /// <summary>now 是否落在提醒时段内。start ≥ end 视为非法配置，回退为全天活跃（不静默吞掉提醒）。</summary>
    public static bool IsActive(DateTime now, TimeOnly start, TimeOnly end)
    {
        if (start >= end)
            return true;

        var t = TimeOnly.FromDateTime(now);
        return t >= start && t < end;
    }
}

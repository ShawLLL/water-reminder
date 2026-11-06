namespace WaterReminder.App.Tests;

/// <summary>作息门控：时段内提醒、时段外冻结；非法配置（start≥end）回退全天活跃。</summary>
public class ActiveHoursTests
{
    private static readonly TimeOnly Start = new(9, 0);
    private static readonly TimeOnly End = new(21, 0);

    [Theory]
    [InlineData("2026-11-06 09:00", true)]   // 边界：起点含
    [InlineData("2026-11-06 12:30", true)]
    [InlineData("2026-11-06 20:59", true)]
    [InlineData("2026-11-06 21:00", false)]  // 边界：终点不含
    [InlineData("2026-11-06 08:59", false)]
    [InlineData("2026-11-06 00:00", false)]
    public void IsActive_RespectsWindow(string nowText, bool expected)
    {
        var now = DateTime.Parse(nowText);

        Assert.Equal(expected, ActiveHours.IsActive(now, Start, End));
    }

    [Fact]
    public void IsActive_InvalidWindow_FallsBackToAllDay()
    {
        var now = DateTime.Parse("2026-11-06 03:00");

        Assert.True(ActiveHours.IsActive(now, new TimeOnly(21, 0), new TimeOnly(9, 0)));
        Assert.True(ActiveHours.IsActive(now, new TimeOnly(9, 0), new TimeOnly(9, 0)));
    }
}

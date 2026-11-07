namespace WaterReminder.App.Tests;

/// <summary>水位映射：新周期低、临到期高、单调上升；投影不可用回退低水位（不伪造进度）。</summary>
public class WaterLevelTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(60);

    [Fact]
    public void New_cycle_is_at_low_level()
    {
        Assert.Equal(WaterLevel.Low, WaterLevel.FromCountdown(Interval, Interval));
    }

    [Fact]
    public void Mid_cycle_is_halfway_between_low_and_high()
    {
        var level = WaterLevel.FromCountdown(Interval, TimeSpan.FromMinutes(30));

        Assert.Equal((WaterLevel.Low + WaterLevel.High) / 2, level, precision: 3);
    }

    [Fact]
    public void Near_due_approaches_high_but_never_overflows()
    {
        Assert.Equal(WaterLevel.High, WaterLevel.FromCountdown(Interval, TimeSpan.FromSeconds(1)), precision: 3);
        // 逾期（剩余为负）钳制在 High，不溢出
        Assert.Equal(WaterLevel.High, WaterLevel.FromCountdown(Interval, TimeSpan.FromSeconds(-5)));
    }

    [Fact]
    public void Unavailable_projection_falls_back_to_low()
    {
        Assert.Equal(WaterLevel.Low, WaterLevel.FromCountdown(Interval, null));
        Assert.Equal(WaterLevel.Low, WaterLevel.FromCountdown(TimeSpan.Zero, TimeSpan.Zero));
    }

    [Fact]
    public void Level_rises_monotonically_as_remaining_shrinks()
    {
        var samples = new[] { 60, 45, 30, 15, 5, 1 }
            .Select(m => WaterLevel.FromCountdown(Interval, TimeSpan.FromMinutes(m)))
            .ToList();

        Assert.True(samples.SequenceEqual(samples.OrderBy(x => x)));
    }
}

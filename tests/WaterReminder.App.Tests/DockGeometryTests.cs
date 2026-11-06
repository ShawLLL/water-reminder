using System.Windows;

namespace WaterReminder.App.Tests;

public class DockGeometryTests
{
    // 模拟 1920 工作区 + 248 尺寸悬浮框
    private const double WorkMin = 0;
    private const double WorkMax = 1920;
    private const double WindowSize = 248;

    [Theory]
    [InlineData(DockEdge.Right)]
    [InlineData(DockEdge.Left)]
    [InlineData(DockEdge.Top)]
    [InlineData(DockEdge.Bottom)]
    public void HiddenWindowCoverage_IsSubsetOfShownCoverage(DockEdge edge)
    {
        var edgeCoord = edge is DockEdge.Right or DockEdge.Bottom ? WorkMax : WorkMin;

        var shown = OnScreenSpan(edge, shown: true, edgeCoord);
        var hidden = OnScreenSpan(edge, shown: false, edgeCoord);

        // 不变式：隐藏态窗口覆盖 ⊆ 滑出态覆盖。违反时鼠标停在两状态的差异条带
        // （如右缘最靠边的一段）会循环触发 MouseEnter/MouseLeave，悬浮框无限展开-缩回振荡
        Assert.True(hidden.min >= shown.min - 0.001 && hidden.max <= shown.max + 0.001,
            $"{edge}: 隐藏覆盖 [{hidden.min}, {hidden.max}] 未落在滑出覆盖 [{shown.min}, {shown.max}] 内");
    }

    /// <summary>窗口沿吸附轴的屏幕内覆盖区间（越出工作区的部分鼠标够不到，不算覆盖）。</summary>
    private static (double min, double max) OnScreenSpan(DockEdge edge, bool shown, double edgeCoord)
    {
        var pos = DockGeometry.GetDockedPosition(edge, shown, edgeCoord, WindowSize);
        return (Math.Max(pos, WorkMin), Math.Min(pos + WindowSize, WorkMax));
    }

    [Fact]
    public void GetNearestEdge_ReturnsNearestEdge_WhenAllowed()
    {
        var work = new Rect(0, 0, 1920, 1040);

        var edge = DockGeometry.GetNearestEdge(new Point(960, 1000), work, excluded: null);

        Assert.Equal(DockEdge.Bottom, edge);
    }

    [Fact]
    public void GetNearestEdge_SkipsExcludedTaskbarEdge()
    {
        var work = new Rect(0, 0, 1920, 1040);

        // 中心已贴近底部，但底边是任务栏（禁止贴靠）→ 落到次近的可贴靠边
        Assert.Equal(DockEdge.Right, DockGeometry.GetNearestEdge(new Point(1500, 1000), work, DockEdge.Bottom));
        Assert.Equal(DockEdge.Left, DockGeometry.GetNearestEdge(new Point(300, 1000), work, DockEdge.Bottom));

        // 被排除的边恰好是最近的（右缘任务栏、中心贴右）→ 也不能返回它
        Assert.Equal(DockEdge.Top, DockGeometry.GetNearestEdge(new Point(1900, 500), work, DockEdge.Right));
    }

    [Theory]
    [InlineData(null, DockEdge.Right)]
    [InlineData(DockEdge.Bottom, DockEdge.Right)]
    [InlineData(DockEdge.Left, DockEdge.Right)]
    [InlineData(DockEdge.Top, DockEdge.Right)]
    [InlineData(DockEdge.Right, DockEdge.Left)]
    public void GetFallbackEdge_PrefersRight_UnlessRightExcluded(DockEdge? excluded, DockEdge expected)
    {
        Assert.Equal(expected, DockGeometry.GetFallbackEdge(excluded));
    }
}

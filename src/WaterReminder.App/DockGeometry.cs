using System.Windows;

namespace WaterReminder.App;

/// <summary>悬浮框贴边几何（纯函数，便于测试）。</summary>
public static class DockGeometry
{
    /// <summary>隐藏时露出的把手宽度。</summary>
    public const double TabWidth = 14;

    /// <summary>
    /// 吸附方向上窗口的坐标（水平边 = Top，垂直边 = Left）。
    /// shown = 滑出（整窗可见），否则 = 隐藏（只露把手）。
    /// 不变式：两种状态窗口外边界都与工作区边缘齐平（隐藏覆盖 ⊆ 滑出覆盖）——
    /// 否则鼠标停在差异条带会循环触发 MouseEnter/MouseLeave，悬浮框无限展开-缩回振荡。
    /// </summary>
    public static double GetDockedPosition(DockEdge edge, bool shown, double edgeCoord, double windowSize)
        => (edge, shown) switch
        {
            (DockEdge.Right, _) or (DockEdge.Bottom, _) => edgeCoord - (shown ? windowSize : TabWidth),
            (DockEdge.Left, true) or (DockEdge.Top, true) => edgeCoord,
            (DockEdge.Left, false) or (DockEdge.Top, false) => edgeCoord - windowSize + TabWidth,
            _ => throw new ArgumentOutOfRangeException(nameof(edge)),
        };

    /// <summary>
    /// 窗口中心到各工作区边距离最近的吸附边。任务栏贴靠的边通过 <paramref name="excluded"/>
    /// 排除——悬浮框与任务栏贴同一条边会互相争抢边缘、来回闪烁。
    /// </summary>
    public static DockEdge GetNearestEdge(Point center, Rect workArea, DockEdge? excluded)
    {
        var candidates = new (double Distance, DockEdge Edge)[]
        {
            (workArea.Right - center.X, DockEdge.Right),
            (center.X - workArea.Left, DockEdge.Left),
            (center.Y - workArea.Top, DockEdge.Top),
            (workArea.Bottom - center.Y, DockEdge.Bottom),
        };

        var nearest = candidates.First(c => c.Edge != excluded);
        foreach (var candidate in candidates)
            if (candidate.Edge != excluded && candidate.Distance < nearest.Distance)
                nearest = candidate;

        return nearest.Edge;
    }

    /// <summary>保存的吸附边被任务栏占用时的替代边：默认右缘，右缘被占则用左缘。</summary>
    public static DockEdge GetFallbackEdge(DockEdge? excluded)
        => excluded == DockEdge.Right ? DockEdge.Left : DockEdge.Right;
}

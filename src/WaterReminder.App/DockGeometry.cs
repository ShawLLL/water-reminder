using System.Windows;

namespace WaterReminder.App;

/// <summary>悬浮框贴边几何（纯函数，便于测试）。</summary>
public static class DockGeometry
{
    /// <summary>
    /// 静默态可见细条的厚度（贴右/左 = 竖条宽度，贴上/下 = 横条高度）。2px 黑色描边占 4px，
    /// 条内留 4px 显示水位。须小于 WakeWidth。
    /// </summary>
    public const double TabWidth = 8;

    /// <summary>
    /// 静默态窗口留在屏幕内的宽度（唤醒带）。比可见条厚 TabWidth 多出的部分是透明命中区
    /// （不可见但可命中鼠标），鼠标进入整个唤醒带即滑出圆球——5px 细条难命中会导致
    /// 鼠标在条边缘抖动时悬浮球闪烁，加宽唤醒带后悬停更稳定。须小于球径（隐藏覆盖 ⊆ 滑出覆盖，
    /// 否则鼠标停在差异条带会循环触发 MouseEnter/MouseLeave，悬浮框无限展开-缩回振荡）。
    /// </summary>
    public const double WakeWidth = 20;

    /// <summary>
    /// 吸附方向上窗口的坐标（水平边 = Top，垂直边 = Left）。
    /// shown = 滑出（整窗可见），否则 = 隐藏（只露唤醒带 WakeWidth，其中可见条 TabWidth 贴屏幕边缘）。
    /// 不变式：两种状态窗口外边界都与工作区边缘齐平（隐藏覆盖 ⊆ 滑出覆盖）——
    /// 否则鼠标停在差异条带会循环触发 MouseEnter/MouseLeave，悬浮框无限展开-缩回振荡。
    /// </summary>
    public static double GetDockedPosition(DockEdge edge, bool shown, double edgeCoord, double windowSize)
        => (edge, shown) switch
        {
            (DockEdge.Right, _) or (DockEdge.Bottom, _) => edgeCoord - (shown ? windowSize : WakeWidth),
            (DockEdge.Left, true) or (DockEdge.Top, true) => edgeCoord,
            (DockEdge.Left, false) or (DockEdge.Top, false) => edgeCoord - windowSize + WakeWidth,
            _ => throw new ArgumentOutOfRangeException(nameof(edge)),
        };

    /// <summary>
    /// 窗口中心到最近工作区边的距离。任务栏贴靠的边通过 <paramref name="excluded"/>
    /// 排除——悬浮框与任务栏贴同一条边会互相争抢边缘、来回闪烁。
    /// 拖放后据此判定是吸附回边缘（距离近）还是落入屏幕中部自由悬浮（距离远）。
    /// </summary>
    public static double GetNearestEdgeDistance(Point center, Rect workArea, DockEdge? excluded)
    {
        var candidates = new (double Distance, DockEdge Edge)[]
        {
            (workArea.Right - center.X, DockEdge.Right),
            (center.X - workArea.Left, DockEdge.Left),
            (center.Y - workArea.Top, DockEdge.Top),
            (workArea.Bottom - center.Y, DockEdge.Bottom),
        };

        var min = double.MaxValue;
        foreach (var candidate in candidates)
            if (candidate.Edge != excluded && candidate.Distance < min)
                min = candidate.Distance;
        return min;
    }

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

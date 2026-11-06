using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WaterReminder.App;

/// <summary>悬浮框吸附的屏幕边。</summary>
public enum DockEdge
{
    Right,
    Left,
    Top,
    Bottom,
}

/// <summary>
/// 悬浮框（水球形态）：平时贴边自动隐藏（露出把手），鼠标触及滑出；球内显示今日已喝次数，倒计时/文案在 Tooltip。
/// 提醒弹出时钉在屏上；单击（任意时刻）= 我喝了/补记一次；提醒中右键 = 稍后，平时右键 = 菜单（面板/设置/退出）；可拖到任意一条边吸附。
/// 全部状态由引擎事件驱动，本类只呈现。
/// </summary>
public partial class FloatingWidget : Window
{
    private const double EdgeMargin = 4;            // 交叉方向上离工作区边缘的距离
    private const double DragClickThreshold = 4;    // 位移小于此值视为单击而非拖动
    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(180);

    private static readonly Brush IdleBrush = new RadialGradientBrush(
        Color.FromArgb(242, 127, 216, 248), Color.FromArgb(242, 41, 182, 246))
    { Center = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 };
    private static readonly Brush RemindingBrush = new RadialGradientBrush(
        Color.FromArgb(245, 79, 195, 247), Color.FromArgb(245, 2, 119, 189))
    { Center = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 };
    private static readonly Brush PausedBrush = new RadialGradientBrush(
        Color.FromArgb(230, 176, 190, 197), Color.FromArgb(230, 120, 144, 156))
    { Center = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 };

    private DockEdge _edge;
    private bool _pinnedOut;       // 提醒弹出期间钉在屏上，不因鼠标离开缩回
    private bool _isReminding;     // 右键语义分岔：提醒中 = 稍后，平时 = 打开菜单
    private bool _isDragging;
    private DateTime _recordedFeedbackUntil = DateTime.MinValue;

    /// <summary>单击（= 我喝了），由 App 回传引擎。</summary>
    public event Action? DrinkClicked;

    /// <summary>右键（= 稍后提醒），由 App 回传引擎。</summary>
    public event Action? LaterClicked;

    /// <summary>拖动后吸附边变化，由 App 持久化。</summary>
    public event Action<DockEdge>? EdgeChanged;

    /// <summary>球上右键菜单：打开今日面板。</summary>
    public event Action? MenuDashboardClicked;

    /// <summary>球上右键菜单：打开设置。</summary>
    public event Action? MenuSettingsClicked;

    /// <summary>球上右键菜单：退出。</summary>
    public event Action? MenuExitClicked;

    /// <summary>当前吸附边（含任务栏边禁用后的修正），App 启动时据此校正持久化值。</summary>
    internal DockEdge CurrentEdge => _edge;

    /// <summary>任务栏贴靠的边（探测失败 = null，不排除任何边）。任务栏边禁止贴靠，
    /// 否则顶置悬浮框与任务栏贴同一条边会互相争抢、来回闪烁。</summary>
    private static readonly DockEdge? TaskbarEdge = QueryTaskbarEdge();

    internal FloatingWidget(DockEdge edge = DockEdge.Right, int ballSize = 52)
    {
        InitializeComponent();
        _edge = edge == TaskbarEdge ? DockGeometry.GetFallbackEdge(TaskbarEdge) : edge;

        SetSize(ballSize);
        // 先居中，再按吸附边归位（垂直边保持纵向居中，水平边保持横向居中）
        var work = SystemParameters.WorkArea;
        Top = work.Top + (work.Height - Height) / 2;
        Left = work.Left + (work.Width - Width) / 2;
        Card.Background = IdleBrush;
        ApplyDockPosition(shown: false);
    }

    /// <summary>设置页切换吸附边（任务栏占用边仍会被修正为替代边）。</summary>
    internal void SetEdge(DockEdge edge)
    {
        _edge = edge == TaskbarEdge ? DockGeometry.GetFallbackEdge(TaskbarEdge) : edge;
        ApplyDockPosition(shown: IsMouseOver || _pinnedOut);
    }

    /// <summary>设置页切换球直径：窗口、圆角、字号同步缩放。</summary>
    internal void SetSize(int diameter)
    {
        Width = Height = diameter;
        Card.CornerRadius = new CornerRadius(diameter / 2.0);
        StatusText.FontSize = diameter * 0.29;
        ApplyDockPosition(shown: IsMouseOver || _pinnedOut);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        if (!_isDragging)
            SlideOut();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (!_isDragging && !_pinnedOut)
            SlideIn();
        base.OnMouseLeave(e);
    }

    private void OnLeftDown(object sender, MouseButtonEventArgs e)
    {
        var before = new Point(Left, Top);
        _isDragging = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 按钮已松开等罕见竞态：当作未拖动处理
        }
        finally
        {
            _isDragging = false;
        }

        var moved = Math.Abs(Left - before.X) + Math.Abs(Top - before.Y);
        if (moved < DragClickThreshold)
        {
            ApplyDockPosition(shown: IsMouseOver || _pinnedOut);
            DrinkClicked?.Invoke();
        }
        else
        {
            SnapToNearestEdge();
        }
    }

    /// <summary>右键分岔：提醒弹出中 = "稍后提醒"（吃掉事件，不弹菜单）；平时 = 打开球上菜单。</summary>
    private void OnRightDown(object sender, MouseButtonEventArgs e)
    {
        if (_isReminding)
        {
            LaterClicked?.Invoke();
            e.Handled = true;
        }
    }

    private void OnMenuDashboard(object sender, RoutedEventArgs e) => MenuDashboardClicked?.Invoke();

    private void OnMenuSettings(object sender, RoutedEventArgs e) => MenuSettingsClicked?.Invoke();

    private void OnMenuExit(object sender, RoutedEventArgs e) => MenuExitClicked?.Invoke();

    /// <summary>引擎 ShowReminder：滑出并钉住，切换提醒面孔并开始脉冲。</summary>
    internal void OnReminding()
    {
        _pinnedOut = true;
        _isReminding = true;
        StartPulse();
        SlideOut();
    }

    /// <summary>引擎 HideReminder（右键/忽略）：解除钉住并缩回。</summary>
    internal void OnReminderHidden()
    {
        _pinnedOut = false;
        _isReminding = false;
        StopPulse();
        if (!IsMouseOver)
            SlideIn();
    }

    /// <summary>引擎 DrinkRecorded：解除钉住、短暂显示"已记录"正反馈；鼠标已离开则直接缩回。</summary>
    internal void OnDrinkRecorded()
    {
        _pinnedOut = false;
        _isReminding = false;
        StopPulse();
        _recordedFeedbackUntil = DateTime.UtcNow + TimeSpan.FromSeconds(2.5);
        if (!IsMouseOver)
            SlideIn();
    }

    /// <summary>每秒刷新显示（App 的计时器在喂完引擎后调用）。
    /// 球内显示今日已喝次数，倒计时/完整文案放 Tooltip。</summary>
    internal void Refresh(bool isReminding, TimeSpan? nextReminderIn, int todayCount, bool isPaused)
    {
        if (isPaused)
        {
            Card.Background = PausedBrush;
            StatusText.Text = "😴";
            Card.ToolTip = $"休息中（不在提醒时段）· 今日已喝 {todayCount} 次";
        }
        else if (isReminding)
        {
            Card.Background = RemindingBrush;
            StatusText.Text = "💧";
            Card.ToolTip = "该喝水了！单击 = 我喝了 · 右键 = 稍后";
        }
        else if (DateTime.UtcNow < _recordedFeedbackUntil)
        {
            Card.Background = IdleBrush;
            StatusText.Text = "✓";
            Card.ToolTip = $"已记录一次，继续保持 · 今日 {todayCount} 次";
        }
        else
        {
            Card.Background = IdleBrush;
            StatusText.Text = todayCount.ToString();
            var countdown = nextReminderIn is { } remaining
                ? (int)Math.Ceiling(remaining.TotalMinutes) >= 1
                    ? $"下次提醒 {(int)Math.Ceiling(remaining.TotalMinutes)} 分钟"
                    : "下次提醒 马上"
                : "稍后再提醒你";
            Card.ToolTip = $"今日已喝 {todayCount} 次 · {countdown} · 单击记一次";
        }
    }

    private void StartPulse()
    {
        var animation = new DoubleAnimation(1.0, 1.12, TimeSpan.FromMilliseconds(600))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Pulse.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        Pulse.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void StopPulse()
    {
        Pulse.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        Pulse.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Pulse.ScaleX = 1;
        Pulse.ScaleY = 1;
    }

    private void SnapToNearestEdge()
    {
        var work = SystemParameters.WorkArea;
        var center = new Point(Left + Width / 2, Top + Height / 2);

        _edge = DockGeometry.GetNearestEdge(center, work, TaskbarEdge);
        EdgeChanged?.Invoke(_edge);
        ApplyDockPosition(shown: true);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(int message, ref AppBarData data);

    /// <summary>询问系统任务栏贴靠哪条边（ABM_GETTASKBARPOS，主屏任务栏）。</summary>
    private static DockEdge? QueryTaskbarEdge()
    {
        var data = new AppBarData { cbSize = Marshal.SizeOf<AppBarData>() };
        if (SHAppBarMessage(5 /* ABM_GETTASKBARPOS */, ref data) == IntPtr.Zero)
            return null;

        return data.uEdge switch
        {
            0 => DockEdge.Left,    // ABE_LEFT
            1 => DockEdge.Top,     // ABE_TOP
            2 => DockEdge.Right,   // ABE_RIGHT
            3 => DockEdge.Bottom,  // ABE_BOTTOM
            _ => null,
        };
    }

    private void SlideOut() => ApplyDockPosition(shown: true);

    private void SlideIn() => ApplyDockPosition(shown: false);

    /// <summary>按当前吸附边计算滑出/缩回位置（拖动过的纵向/横向位置保留，clamp 在工作区内）。</summary>
    private void ApplyDockPosition(bool shown)
    {
        var work = SystemParameters.WorkArea;

        if (_edge is DockEdge.Right or DockEdge.Left)
        {
            Top = Math.Clamp(Top, work.Top + EdgeMargin, work.Bottom - Height - EdgeMargin);
            BeginAnimation(TopProperty, null);
            var edgeCoord = _edge == DockEdge.Right ? work.Right : work.Left;
            SlideHorizontal(DockGeometry.GetDockedPosition(_edge, shown, edgeCoord, Width));
        }
        else
        {
            Left = Math.Clamp(Left, work.Left + EdgeMargin, work.Right - Width - EdgeMargin);
            BeginAnimation(LeftProperty, null);
            var edgeCoord = _edge == DockEdge.Top ? work.Top : work.Bottom;
            SlideVertical(DockGeometry.GetDockedPosition(_edge, shown, edgeCoord, Height));
        }
    }

    private void SlideHorizontal(double left)
    {
        var animation = Ease(new DoubleAnimation(left, SlideDuration));
        BeginAnimation(LeftProperty, animation);
    }

    private void SlideVertical(double top)
    {
        var animation = Ease(new DoubleAnimation(top, SlideDuration));
        BeginAnimation(TopProperty, animation);
    }

    private static DoubleAnimation Ease(DoubleAnimation animation)
    {
        animation.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
        return animation;
    }
}

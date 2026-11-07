using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WaterReminder.Engine;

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
/// 悬浮框（水球形态）：贴边静默态为长方形水位条（露出条带、带静态水位线），鼠标触及滑出为
/// 圆形（倒计时态圆形水体 + 波动水位线）；拖到屏幕中部则自由悬浮、常驻圆形，不随鼠标缩回。
/// 倒计时态显示程序绘制水位（提醒周期进度，非饮水量）+ 今日次数小字；提醒态播放布布 GIF
/// （首次/重弹不同素材，素材缺失回退渐变球 + 💧）；记录成功播开心短动画；休息态低水位静态。
/// 单击（任意时刻）= 我喝了/补记一次；提醒中右键 = 稍后，平时右键 = 菜单；可拖到任意一条边吸附。
/// 全部状态由引擎事件驱动，本类只呈现。
/// </summary>
public partial class FloatingWidget : Window
{
    private const double EdgeMargin = 4;            // 交叉方向上离工作区边缘的距离
    private const double DragClickThreshold = 4;    // 位移小于此值视为单击而非拖动
    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan HoldDuration = TimeSpan.FromMilliseconds(500);   // 鼠标移出后停留多久再收起

    private static readonly Uri DrinkingGifUri = new("pack://application:,,,/Assets/bubu-drinking.gif");
    private static readonly Uri AgainGifUri = new("pack://application:,,,/Assets/bubu-reminder-again.gif");
    private static readonly Uri HappyGifUri = new("pack://application:,,,/Assets/bubu-happy.gif");

    private static readonly Brush IdleBrush = new RadialGradientBrush(
        Color.FromArgb(242, 246, 246, 246), Color.FromArgb(242, 208, 211, 215))
    { Center = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 };
    private static readonly Brush RemindingBrush = new RadialGradientBrush(
        Color.FromArgb(245, 250, 250, 250), Color.FromArgb(245, 220, 223, 227))
    { Center = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 };
    private static readonly Brush PausedBrush = new RadialGradientBrush(
        Color.FromArgb(230, 207, 226, 232), Color.FromArgb(230, 144, 164, 174))
    { Center = new Point(0.35, 0.3), RadiusX = 0.9, RadiusY = 0.9 };

    private enum Feedback { None, Success, Failed }

    private DockEdge _edge;
    private int _diameter = 52;
    private double _waterProgress = WaterLevel.Low;
    private double _wavePeriod = 26;      // 波动水面线一个周期的平移量（无缝循环动画）
    private bool _undocked;               // 拖到屏幕中部：自由悬浮、常驻圆形，不随鼠标离开缩回
    private bool _pinnedOut;              // 提醒弹出期间钉在屏上，不因鼠标离开缩回
    private bool _isReminding;            // 右键语义分岔：提醒中 = 稍后，平时 = 打开菜单
    private bool _isDragging;
    private DispatcherTimer? _holdTimer;  // 鼠标移出后的延迟收起计时器（防误隐藏）
    private Feedback _feedback = Feedback.None;
    private DateTime _feedbackUntil = DateTime.MinValue;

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

    /// <summary>圆球是否该保持滑出：自由悬浮（拖到中部）或鼠标正悬停或提醒钉住。</summary>
    private bool IsCircleShown => _undocked || IsMouseOver || _pinnedOut;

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
        UpdateBar();
        ShowStrip();
        ApplyDockPosition(shown: false);
    }

    /// <summary>设置页切换吸附边（任务栏占用边仍会被修正为替代边）；切边即回到贴边模式。</summary>
    internal void SetEdge(DockEdge edge)
    {
        _edge = edge == TaskbarEdge ? DockGeometry.GetFallbackEdge(TaskbarEdge) : edge;
        _undocked = false;
        UpdateBar();
        ApplyWater();
        ApplyDockPosition(shown: IsCircleShown);
    }

    /// <summary>静默细条随吸附边换位置：贴右/左为竖条、贴上/下为横条；条厚 = TabWidth，
    /// 条长 = 窗口沿吸附轴全长（与水位灌水长度一致）。
    /// 条贴在屏幕边缘一侧（边距 diameter - WakeWidth，否则条会滑出屏幕外只剩透明唤醒带）；
    /// 唤醒带 WakeWidth 的其余部分是透明命中区（扩大唤醒范围）。
    /// 水位沿条长轴灌水：竖条从下往上、横条从左往右，细条下仍一眼可见水位进度。</summary>
    private void UpdateBar()
    {
        var edgeInset = _diameter - DockGeometry.WakeWidth;
        if (_edge is DockEdge.Right or DockEdge.Left)
        {
            SilentBar.Width = DockGeometry.TabWidth;
            SilentBar.Height = double.NaN;
            SilentBar.VerticalAlignment = VerticalAlignment.Stretch;
            SilentBar.HorizontalAlignment = _edge == DockEdge.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            SilentBar.Margin = _edge == DockEdge.Right
                ? new Thickness(0, 0, edgeInset, 0)
                : new Thickness(edgeInset, 0, 0, 0);

            // 竖条：水从下往上灌
            BarWater.VerticalAlignment = VerticalAlignment.Bottom;
            BarWater.HorizontalAlignment = HorizontalAlignment.Stretch;
            BarWater.Width = double.NaN;
        }
        else
        {
            SilentBar.Width = double.NaN;
            SilentBar.Height = DockGeometry.TabWidth;
            SilentBar.HorizontalAlignment = HorizontalAlignment.Stretch;
            SilentBar.VerticalAlignment = _edge == DockEdge.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            SilentBar.Margin = _edge == DockEdge.Top
                ? new Thickness(0, edgeInset, 0, 0)
                : new Thickness(0, 0, 0, edgeInset);

            // 横条：水从左往右灌
            BarWater.HorizontalAlignment = HorizontalAlignment.Left;
            BarWater.VerticalAlignment = VerticalAlignment.Stretch;
            BarWater.Height = double.NaN;
        }
    }

    /// <summary>设置页切换球直径：窗口、圆形裁切、圆角、字号、水位、波动水面同步缩放。</summary>
    internal void SetSize(int diameter)
    {
        _diameter = diameter;
        Width = Height = diameter;
        Card.Clip = new EllipseGeometry(new Rect(0, 0, diameter, diameter));
        StatusText.FontSize = diameter * 0.29;
        CountText.FontSize = Math.Max(11, diameter * 0.25);
        BuildWave(diameter);
        ApplyWater();
        ApplyDockPosition(shown: IsCircleShown);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        CancelHold();
        // 中部自由悬浮常驻圆形，无需滑出
        if (!_isDragging && !_undocked)
            SlideOut();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        // 提醒钉住 / 中部自由悬浮都不缩回；否则延迟收起，鼠标稍微移出也不容易误隐藏
        if (!_isDragging && !_pinnedOut && !_undocked)
            StartHold();
        base.OnMouseLeave(e);
    }

    /// <summary>启动延迟收起计时器：鼠标移出后停留 HoldDuration 再收起；期间鼠标回来会取消。</summary>
    private void StartHold()
    {
        CancelHold();
        _holdTimer = new DispatcherTimer { Interval = HoldDuration };
        _holdTimer.Tick += (_, _) =>
        {
            _holdTimer?.Stop();
            _holdTimer = null;
            // 计时期间可能重新进入 / 被提醒钉住 / 变自由悬浮，都不要再收起
            if (!IsMouseOver && !_pinnedOut && !_undocked)
                SlideIn();
        };
        _holdTimer.Start();
    }

    private void CancelHold()
    {
        if (_holdTimer is null)
            return;
        _holdTimer.Stop();
        _holdTimer = null;
    }

    private void OnLeftDown(object sender, MouseButtonEventArgs e)
    {
        // 停掉滑出/缩回动画，否则点击瞬间窗口被动画带着动，位移会被误判成"拖动"而吞掉记杯
        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);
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
            ApplyDockPosition(shown: IsCircleShown);
            // 只有落在可见交互目标（圆球 / 静默条）上才算"我喝了"；透明唤醒带只负责唤醒、不记杯。
            // 用 e.OriginalSource（事件自带命中元素）判定，不用 e.GetPosition(this)——后者在该
            // 顶层透明 Window 上恒返回 (0,0)，会把点击都判定到窗口边框上导致永远不记杯。
            if (HitVisibleTarget(e.OriginalSource as DependencyObject))
                DrinkClicked?.Invoke();
        }
        else
        {
            AfterDrag();
        }
    }

    /// <summary>点击命中的元素是否落在可见交互目标（圆球 Card / 静默条 SilentBar）上。
    /// 沿视觉树上溯到窗口/背景的透明唤醒带命中不算，避免在唤醒带点中屏幕内容时误记一杯。</summary>
    private bool HitVisibleTarget(DependencyObject? source)
    {
        for (var el = source; el is not null; el = VisualTreeHelper.GetParent(el))
        {
            if (ReferenceEquals(el, SilentBar) || ReferenceEquals(el, Card))
                return true;
        }
        return false;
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

    /// <summary>引擎 ShowReminder：滑出并钉住，按首次/重弹播对应 GIF；素材缺失回退渐变球 + 💧。</summary>
    internal void OnReminding(ReminderKind kind)
    {
        _pinnedOut = true;
        _isReminding = true;
        _feedback = Feedback.None;
        StartPulse();

        var uri = kind == ReminderKind.First ? DrinkingGifUri : AgainGifUri;
        if (GifLayer.Load(uri, repeat: true))
        {
            Card.Background = RemindingBrush;
            StatusText.Text = "";
            CountText.Text = "";
            GifLayer.Visibility = Visibility.Visible;
            GifLayer.Start();
        }
        else
        {
            // 回退：提醒态渐变球 + 水滴符号
            Card.Background = RemindingBrush;
            StatusText.Text = "💧";
        }
        SlideOut();
    }

    /// <summary>引擎 HideReminder（右键/忽略）：解除钉住、停动画、立即转回水位样式并缩回。</summary>
    internal void OnReminderHidden()
    {
        _pinnedOut = false;
        _isReminding = false;
        StopPulse();
        RestoreIdleVisual();
        if (!IsMouseOver)
            SlideIn();
    }

    /// <summary>记录保存成功：循环播开心 GIF，写死 2.5 秒后隐藏并回归水位样式；缺失回退 ✓（短时长）。</summary>
    internal void OnDrinkRecorded()
    {
        _pinnedOut = false;
        _isReminding = false;
        StopPulse();
        HideGif();

        if (GifLayer.Load(HappyGifUri, repeat: true))
        {
            StatusText.Text = "";
            CountText.Text = "";
            GifLayer.Visibility = Visibility.Visible;
            GifLayer.Start();
        }
        else
        {
            StatusText.Text = "✓";
        }

        _feedback = Feedback.Success;
        _feedbackUntil = DateTime.UtcNow + FeedbackDuration;
        if (!IsMouseOver)
            SlideIn();
    }

    /// <summary>记录保存失败：⚠ 非阻断提示，不播成功动画、计数不增（由 App 保证）。</summary>
    internal void OnDrinkFailed()
    {
        _pinnedOut = false;
        _isReminding = false;
        StopPulse();
        HideGif();

        StatusText.Text = "⚠";
        _feedback = Feedback.Failed;
        _feedbackUntil = DateTime.UtcNow + FeedbackDuration;
        if (!IsMouseOver)
            SlideIn();
    }

    /// <summary>每秒刷新显示（App 的计时器调用）。倒计时水位只表达提醒周期进度。</summary>
    internal void Refresh(bool isReminding, TimeSpan? nextReminderIn, double waterProgress, int todayCount, bool isPaused)
    {
        _waterProgress = waterProgress;

        if (_feedback != Feedback.None && DateTime.UtcNow >= _feedbackUntil)
        {
            _feedback = Feedback.None;
            RestoreIdleVisual();
        }

        if (_feedback == Feedback.Success)
        {
            Card.ToolTip = "记下啦，继续保持";
            return;
        }
        if (_feedback == Feedback.Failed)
        {
            Card.ToolTip = "这次没能保存记录，请检查文件权限或磁盘空间";
            return;
        }

        // 休息态：低水位静态、不涨不播；引擎若有挂起提醒（时段边界冻结）状态保留但视觉按休息呈现
        if (isPaused)
        {
            HideGif();
            StopPulse();
            Card.Background = PausedBrush;
            _waterProgress = WaterLevel.Low;
            ApplyWater();
            StatusText.Text = "";
            CountText.Text = todayCount.ToString();
            Card.ToolTip = "现在是休息时间";
            return;
        }

        if (isReminding)
        {
            // 视觉已在 OnReminding 备好（GIF 或回退），这里只维护提示文案
            Card.ToolTip = "该喝水了哦";
            return;
        }

        // 倒计时：水位 + 今日次数小字；剩余不足 1 分钟按 1 分钟显示，不出现"0 分钟后"
        Card.Background = IdleBrush;
        ApplyWater();
        StatusText.Text = "";
        CountText.Text = todayCount.ToString();
        Card.ToolTip = nextReminderIn is { } remaining
            ? $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))} 分钟后要喝水了哦"
            : "稍后再提醒你…";
    }

    /// <summary>显示配置变化（多屏/DPI/分辨率）：重新夹取到可见工作区。</summary>
    internal void ReclampToWorkArea() => ApplyDockPosition(shown: IsCircleShown);

    /// <summary>同步两处水位：圆形水体按球径灌水；静默细条沿条长轴灌水
    /// （贴右/左竖条按球径从下往上、贴上/下横条按球径从左往右）。同一进度值一眼可见剩余多少。</summary>
    private void ApplyWater()
    {
        WaterLayer.Height = _waterProgress * _diameter;
        if (_edge is DockEdge.Right or DockEdge.Left)
            BarWater.Height = _waterProgress * _diameter;
        else
            BarWater.Width = _waterProgress * _diameter;
    }

    /// <summary>按当前球径重建波动水面线：条带宽 3 倍球径、整数个周期，平移一个周期即无缝循环。
    /// 顶部正弦水线 + 平底，与下方水体同色系衔接，形成"波动水位线"。</summary>
    private void BuildWave(int diameter)
    {
        var period = Math.Max(12, diameter * 0.5);       // 一个波峰-波谷周期
        const double height = 7;                          // 水线带高度
        const double mid = 4;                             // 水线中线（y）
        const double amp = 2;                             // 波动幅度
        var cycles = Math.Max(1, (int)Math.Ceiling(diameter * 3 / period));
        var width = cycles * period;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(0, mid), isFilled: true, isClosed: true);
            for (var i = 0; i < cycles; i++)
            {
                var x0 = i * period;
                ctx.QuadraticBezierTo(new Point(x0 + period * 0.25, mid - amp), new Point(x0 + period * 0.5, mid), false, false);
                ctx.QuadraticBezierTo(new Point(x0 + period * 0.75, mid + amp), new Point(x0 + period, mid), false, false);
            }
            ctx.LineTo(new Point(width, height), false, false);
            ctx.LineTo(new Point(0, height), false, false);
        }
        geometry.Freeze();

        Wave.Width = width;
        Wave.Height = height;
        Wave.Data = geometry;
        _wavePeriod = period;
        StartRipple();
    }

    /// <summary>波动水位线动画：水平平移一个周期后无缝循环，造成水面波动的视觉效果。</summary>
    private void StartRipple()
    {
        var animation = new DoubleAnimation(0, -_wavePeriod, TimeSpan.FromSeconds(2.5))
        {
            RepeatBehavior = RepeatBehavior.Forever,
        };
        WaveShift.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    private void HideGif()
    {
        GifLayer.Stop();
        GifLayer.Visibility = Visibility.Collapsed;
    }

    /// <summary>GIF 阶段结束：隐藏角色层并立即转回倒计时水位样式（背景灰白 + 水位 + 清状态文字）。</summary>
    private void RestoreIdleVisual()
    {
        HideGif();
        Card.Background = IdleBrush;
        ApplyWater();
        StatusText.Text = "";
    }

    /// <summary>拖放结束：靠近某条边 → 吸附回贴边模式；落在屏幕中部 → 自由悬浮、常驻圆形。</summary>
    private void AfterDrag()
    {
        var work = SystemParameters.WorkArea;
        var center = new Point(Left + Width / 2, Top + Height / 2);

        if (DockGeometry.GetNearestEdgeDistance(center, work, TaskbarEdge) > UndockThreshold)
        {
            _undocked = true;
            ShowBall();
            ApplyDockPosition(shown: true);   // 只夹取回可见工作区，不做吸附滑动
            return;
        }

        _undocked = false;
        _edge = DockGeometry.GetNearestEdge(center, work, TaskbarEdge);
        EdgeChanged?.Invoke(_edge);
        ShowBall();
        ApplyDockPosition(shown: true);
    }

    /// <summary>判定"屏幕中部自由悬浮"的最近边距离阈值：球径 1.5 倍，下限 80px。
    /// 比这更近就视为贴边（吸附），更远则视为拖到中部（常驻圆形）。</summary>
    private double UndockThreshold => Math.Max(_diameter * 1.5, 80);

    private void StartPulse()
    {
        // 脉冲只做 0.92→1.0 的收缩呼吸：窗口恰好等于球径，任何 >1.0 的放大都会
        // 被正方形窗口边界硬裁（圆球四角被削平），撑满画布的 GIF（如重弹素材）尤其明显
        var animation = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(600))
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

    /// <summary>滑出（激活）：圆球可见、长方条收起，窗口滑入屏幕。</summary>
    private void SlideOut()
    {
        ShowBall();
        ApplyDockPosition(shown: true);
    }

    /// <summary>滑入（静默）：长方形水位条可见、圆球收起，窗口滑出只露长方形条。
    /// 中部自由悬浮常驻圆形，永不缩回。</summary>
    private void SlideIn()
    {
        if (_undocked)
            return;
        ShowStrip();
        ApplyDockPosition(shown: false);
    }

    /// <summary>互斥切换：显示圆球（隐藏长方条与圆形描边）。</summary>
    private void ShowBall()
    {
        Card.Visibility = Visibility.Visible;
        DropOutline.Visibility = Visibility.Visible;
        SilentBar.Visibility = Visibility.Collapsed;
    }

    /// <summary>互斥切换：显示长方形水位条（隐藏圆球与描边），静默态只有长方形条。</summary>
    private void ShowStrip()
    {
        Card.Visibility = Visibility.Collapsed;
        DropOutline.Visibility = Visibility.Collapsed;
        SilentBar.Visibility = Visibility.Visible;
    }

    /// <summary>按当前吸附边计算滑出/缩回位置（拖动过的纵向/横向位置保留，clamp 在工作区内）。
    /// 中部自由悬浮态不做吸附滑动，只把位置夹取进可见工作区。</summary>
    private void ApplyDockPosition(bool shown)
    {
        var work = SystemParameters.WorkArea;

        if (_undocked)
        {
            Top = Math.Clamp(Top, work.Top + EdgeMargin, work.Bottom - Height - EdgeMargin);
            Left = Math.Clamp(Left, work.Left + EdgeMargin, work.Right - Width - EdgeMargin);
            return;
        }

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

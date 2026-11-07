using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using H.NotifyIcon;
using WaterReminder.Engine;

namespace WaterReminder.App;

/// <summary>
/// v0.3 托盘壳：薄适配器——真实计时器喂引擎（受作息时段门控）、引擎事件呈现为悬浮球/托盘，
/// 托盘左键开今日面板。自身不含提醒逻辑。
/// </summary>
public partial class App : Application
{
    /// <summary>单例守卫：整机只允许一个实例（用户可能从桌面/Downloads 多个副本双击）。</summary>
    private static Mutex? _singleInstance;

    /// <summary>本实例是否持有单例互斥体（第二实例不持有，退出时不能 Release，否则抛 ApplicationException）。</summary>
    private static bool _ownsMutex;

    private ReminderEngine _engine = null!;
    private Stopwatch _clock = null!;
    private TaskbarIcon? _tray;
    private FloatingWidget _widget = null!;
    private DashboardWindow? _dashboard;
    // 数据根目录：便携模式（exe 旁 data\）优先，否则 %APPDATA%\WaterReminder
    private readonly SettingsStore _settingsStore = new(DataDirectory.Current);
    private readonly DrinkLogStore _drinkLog = new(Path.Combine(DataDirectory.Current, "logs"));
    private Settings _settings = new();
    private DateTime _countedDay = DateTime.MinValue;
    private int _todayCount;

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstance = new Mutex(initiallyOwned: true, "WaterReminder.SingleInstance.v1", out var createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            MessageBox.Show("「你咋还不喝水啊」已经在运行了，看屏幕边缘的悬浮球或托盘图标。", "你咋还不喝水啊");
            Shutdown();
            return;
        }

        base.OnStartup(e);

        _settings = _settingsStore.Load();
        _engine = new ReminderEngine(TimeSpan.FromMinutes(_settings.IntervalMinutes), _settings.Mode);
        _engine.EventRaised += OnEngineEvent;
        ReloadTodayCount();

        _clock = Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        timer.Tick += (_, _) =>
        {
            // 作息门控：时段外冻结引擎（倒计时次日到点继续），悬浮球显示休息中
            var active = ActiveHours.IsActive(DateTime.Now, _settings.EffectiveActiveStart, _settings.EffectiveActiveEnd);
            if (active)
                _engine.Tick(_clock.Elapsed);

            if (DateTime.Now.Date != _countedDay)
                ReloadTodayCount();

            var interval = TimeSpan.FromMinutes(_settings.IntervalMinutes);
            var remaining = _engine.NextReminderIn;
            _widget.Refresh(_engine.IsReminding, remaining,
                WaterLevel.FromCountdown(interval, remaining), _todayCount, isPaused: !active);
        };
        timer.Start();

        _widget = new FloatingWidget(_settings.Edge, _settings.BallSize);
        _widget.DrinkClicked += () => _engine.Click();
        _widget.LaterClicked += () => _engine.RightClick();
        _widget.MenuDashboardClicked += OpenDashboard;
        _widget.MenuSettingsClicked += OpenSettings;
        _widget.MenuExitClicked += Shutdown;
        _widget.EdgeChanged += edge =>
        {
            _settings = _settings with { Edge = edge };
            _settingsStore.Save(_settings);
        };
        _widget.Show();

        // 保存的吸附边若被任务栏占用，悬浮框已在构造时修正为替代边——固化下来
        if (_widget.CurrentEdge != _settings.Edge)
        {
            _settings = _settings with { Edge = _widget.CurrentEdge };
            _settingsStore.Save(_settings);
        }

        // 托盘图标是唯一常驻入口：优先 exe 旁的 Assets\app.ico（用户换图自定义），
        // 缺失回退内嵌资源（单文件分发场景）；都没有才报错干净退出，不留无入口的后台实例
        System.Drawing.Icon trayIcon;
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(iconPath))
            {
                trayIcon = new System.Drawing.Icon(iconPath);
            }
            else
            {
                var res = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
                trayIcon = res is null
                    ? throw new FileNotFoundException("内嵌托盘图标资源缺失")
                    : new System.Drawing.Icon(res.Stream);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or FileNotFoundException)
        {
            MessageBox.Show("启动失败：托盘图标加载失败（Assets\\app.ico 与内嵌资源均不可用）。", "你咋还不喝水啊");
            Shutdown();
            return;
        }
        _tray = new TaskbarIcon
        {
            ToolTipText = "你咋还不喝水啊",
            Icon = trayIcon,
            ContextMenu = BuildTrayMenu(),
        };
        _tray.TrayLeftMouseDown += (_, _) => Dispatcher.Invoke(OpenDashboard);

        // 多屏/DPI/分辨率变化：悬浮球重新夹取到可见工作区
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged +=
            (_, _) => Dispatcher.Invoke(() => _widget.ReclampToWorkArea());

        // 下载后首次运行：先弹引导（欢迎文案 + 基本设置），完成前每轮启动都会再弹
        if (!_settings.SetupCompleted)
            OpenSettings(firstRun: true);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 单例拒绝/图标缺失等路径会在 _tray 赋值前就 Shutdown，这里必须判空
        _tray?.Dispose();
        if (_ownsMutex)
            _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private void ReloadTodayCount()
    {
        _countedDay = DateTime.Now.Date;
        _todayCount = _drinkLog.Load().Count;
    }

    private void OnEngineEvent(EngineEvent @event)
    {
        switch (@event)
        {
            case ShowReminder show:
                _widget.OnReminding(show.Kind);
                break;

            case HideReminder:
                _widget.OnReminderHidden();
                break;

            case DrinkRecorded:
                // 引擎时间是无启动起算的流逝时间，记录采用墙钟（与事件同拍，误差 ≤1 个 tick）。
                // 只有日志真正落盘才给正反馈/加计数；失败给非阻断错误提示（倒计时已按点击成功处理，不连弹）
                if (_drinkLog.Append(DateTime.Now))
                {
                    _todayCount++;
                    _widget.OnDrinkRecorded();
                    _dashboard?.Refresh();
                }
                else
                {
                    _widget.OnDrinkFailed();
                }
                break;
        }
    }

    /// <summary>打开（或激活已打开的）今日面板。</summary>
    private void OpenDashboard()
    {
        if (_dashboard is { } existing)
        {
            existing.Activate();
            return;
        }

        _dashboard = new DashboardWindow(_drinkLog,
            snapshot: () =>
            {
                var a = ActiveHours.IsActive(DateTime.Now, _settings.EffectiveActiveStart, _settings.EffectiveActiveEnd);
                return (a, _engine.IsReminding, _engine.NextReminderIn);
            },
            // 引擎 Click 会抛 DrinkRecorded 事件，悬浮球反馈与面板刷新都在事件里完成
            onDrink: () => _engine.Click(),
            onSettings: () => Dispatcher.Invoke(OpenSettings));
        _dashboard.Closed += (_, _) => _dashboard = null;
        _dashboard.Show();
        _dashboard.Activate();
    }

    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu();

        var dashboardItem = new MenuItem { Header = "今日面板(_D)…" };
        dashboardItem.Click += (_, _) => Dispatcher.Invoke(OpenDashboard);

        var settingsItem = new MenuItem { Header = "设置(_S)…" };
        settingsItem.Click += (_, _) => Dispatcher.Invoke(OpenSettings);

        var exitItem = new MenuItem { Header = "退出(_X)" };
        exitItem.Click += (_, _) => Shutdown();

        menu.Items.Add(dashboardItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);
        return menu;
    }

    private void OpenSettings() => OpenSettings(firstRun: false);

    private void OpenSettings(bool firstRun)
    {
        var window = new SettingsWindow(_settings,
            (minutes, mode, start, end, edge, ballSize) =>
            {
                // 首启语义（ADR 见 docs/product/phase-2.md 3.6）：只有引导窗的「开始使用」
                // 才把 SetupCompleted 置真；普通设置窗口的应用不再附带完成引导
                _settings = _settings with
                {
                    IntervalMinutes = minutes,
                    Mode = mode,
                    ActiveStart = start,
                    ActiveEnd = end,
                    Edge = edge,
                    BallSize = ballSize,
                    SetupCompleted = firstRun || _settings.SetupCompleted,
                };
                _engine.SetInterval(TimeSpan.FromMinutes(minutes));
                _engine.SetMode(mode);
                _widget.SetEdge(_settings.Edge);   // 传持久化边：若被任务栏占用由悬浮球自行修正
                _widget.SetSize(ballSize);
                _settingsStore.Save(_settings);
            }, firstRun);
        window.Show();
        window.Activate();
    }
}

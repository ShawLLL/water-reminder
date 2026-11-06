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

    private ReminderEngine _engine = null!;
    private Stopwatch _clock = null!;
    private TaskbarIcon _tray = null!;
    private FloatingWidget _widget = null!;
    private DashboardWindow? _dashboard;
    private readonly SettingsStore _settingsStore = new();
    private readonly DrinkLogStore _drinkLog = new();
    private Settings _settings = new();
    private DateTime _countedDay = DateTime.MinValue;
    private int _todayCount;

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstance = new Mutex(initiallyOwned: true, "WaterReminder.SingleInstance.v1", out var createdNew);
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

            _widget.Refresh(_engine.IsReminding, _engine.NextReminderIn, _todayCount, isPaused: !active);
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

        _tray = new TaskbarIcon
        {
            ToolTipText = "你咋还不喝水啊",
            Icon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")),
            ContextMenu = BuildTrayMenu(),
        };
        _tray.TrayLeftMouseDown += (_, _) => Dispatcher.Invoke(OpenDashboard);

        // 下载后首次运行：先弹引导（欢迎文案 + 基本设置），完成前每轮启动都会再弹
        if (!_settings.SetupCompleted)
            OpenSettings(firstRun: true);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray.Dispose();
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
            case ShowReminder:
                _widget.OnReminding();
                break;

            case HideReminder:
                _widget.OnReminderHidden();
                break;

            case DrinkRecorded:
                // 引擎时间是无启动起算的流逝时间，记录采用墙钟（与事件同拍，误差 ≤1 个 tick）
                _drinkLog.Append(DateTime.Now);
                _todayCount++;
                _widget.OnDrinkRecorded();
                _dashboard?.Refresh();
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
                // 完成一次显式设置（无论首启引导还是托盘菜单）即视为完成首次引导
                _settings = _settings with
                {
                    IntervalMinutes = minutes,
                    Mode = mode,
                    ActiveStart = start,
                    ActiveEnd = end,
                    Edge = edge,
                    BallSize = ballSize,
                    SetupCompleted = true,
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

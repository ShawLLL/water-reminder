using System.Windows;
using System.Windows.Threading;

namespace WaterReminder.App;

/// <summary>
/// 今日面板：今日喝水次数 + 时间点列表 + 下次提醒倒计时 + 快捷操作。
/// 纯展示壳：状态快照与动作全部由 App 注入，打开期间每秒自刷。
/// </summary>
public partial class DashboardWindow : Window
{
    private readonly DrinkLogStore _drinkLog;
    private readonly Func<(bool IsActive, bool IsReminding, TimeSpan? NextIn)> _snapshot;
    private readonly Action _onDrink;
    private readonly Action _onSettings;
    private readonly DispatcherTimer _timer;

    internal DashboardWindow(DrinkLogStore drinkLog,
        Func<(bool IsActive, bool IsReminding, TimeSpan? NextIn)> snapshot,
        Action onDrink, Action onSettings)
    {
        InitializeComponent();
        _drinkLog = drinkLog;
        _snapshot = snapshot;
        _onDrink = onDrink;
        _onSettings = onSettings;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();

        Refresh();
    }

    /// <summary>外部状态变化（如记录了一次喝水）后由 App 主动调用刷新。</summary>
    internal void Refresh()
    {
        var times = _drinkLog.Load();
        CountText.Text = times.Count.ToString();

        TimesList.Items.Clear();
        foreach (var t in times.OrderByDescending(t => t))
            TimesList.Items.Add(t.ToString("HH:mm:ss"));
        EmptyText.Visibility = times.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var (isActive, isReminding, nextIn) = _snapshot();
        NextText.Text = !isActive
            ? "😴 休息中（当前不在提醒时段）"
            : isReminding
                ? "💧 该喝水了！点悬浮球或下方按钮记一次"
                : nextIn is { } remaining
                    ? $"下次提醒 {(int)remaining.TotalMinutes:00}:{remaining.Seconds:00} 后"
                    : "稍后再提醒你…";
    }

    private void OnDrink(object sender, RoutedEventArgs e) => _onDrink();

    private void OnSettings(object sender, RoutedEventArgs e) => _onSettings();
}

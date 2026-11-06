using System.Windows;
using System.Windows.Controls;
using WaterReminder.Engine;

namespace WaterReminder.App;

/// <summary>设置窗口：提醒时段、间隔、悬浮球外观与坚持模式，应用后立即生效并持久化。firstRun=true 为首次运行引导（附欢迎文案，按钮为"开始使用"）。</summary>
public partial class SettingsWindow : Window
{
    /// <summary>悬浮球可选直径（小/中/大），与 SizeBox 的选项一一对应。</summary>
    internal static readonly (string Label, int Diameter)[] SizeOptions = [("小", 44), ("中", 52), ("大", 64)];

    private static readonly DockEdge[] EdgeValues = [DockEdge.Right, DockEdge.Left, DockEdge.Top, DockEdge.Bottom];
    private static readonly string[] EdgeLabels = ["右缘", "左缘", "上缘", "下缘"];

    private readonly Action<int, PersistenceMode, TimeOnly, TimeOnly, DockEdge, int> _apply;

    internal SettingsWindow(Settings current,
        Action<int, PersistenceMode, TimeOnly, TimeOnly, DockEdge, int> apply, bool firstRun = false)
    {
        InitializeComponent();

        // 时段：时 00–23、分 5 分钟步进，下拉选择杜绝格式错误
        for (var h = 0; h < 24; h++)
        {
            StartHourBox.Items.Add(h.ToString("00"));
            EndHourBox.Items.Add(h.ToString("00"));
        }
        for (var m = 0; m < 60; m += 5)
        {
            StartMinuteBox.Items.Add(m.ToString("00"));
            EndMinuteBox.Items.Add(m.ToString("00"));
        }
        SelectTime(StartHourBox, StartMinuteBox, current.EffectiveActiveStart);
        SelectTime(EndHourBox, EndMinuteBox, current.EffectiveActiveEnd);

        IntervalBox.Text = current.IntervalMinutes.ToString();

        foreach (var label in EdgeLabels)
            EdgeBox.Items.Add(label);
        EdgeBox.SelectedIndex = Array.IndexOf(EdgeValues, current.Edge) is var i and >= 0 ? i : 0;

        foreach (var (label, _) in SizeOptions)
            SizeBox.Items.Add(label);
        SizeBox.SelectedIndex = Array.FindIndex(SizeOptions, o => o.Diameter == current.BallSize) is var s and >= 0 ? s : 1;

        (current.Mode switch
        {
            PersistenceMode.LoopCapped => CappedRadio,
            PersistenceMode.LoopEndless => EndlessRadio,
            _ => BoundedRadio,
        }).IsChecked = true;
        _apply = apply;

        if (firstRun)
        {
            Title = "欢迎使用 — 你咋还不喝水啊";
            WelcomeCard.Visibility = Visibility.Visible;
            ApplyButton.Content = "开始使用(_S)";
        }
    }

    private static void SelectTime(ComboBox hourBox, ComboBox minuteBox, TimeOnly time)
    {
        hourBox.SelectedIndex = time.Hour;
        // 分钟按 5 分钟步进取最近档（旧配置可能出现非 5 的倍数值）
        minuteBox.SelectedIndex = Math.Clamp((int)Math.Round(time.Minute / 5.0), 0, 11);
    }

    private void OnStepUp(object sender, RoutedEventArgs e) => Step(5);

    private void OnStepDown(object sender, RoutedEventArgs e) => Step(-5);

    private void Step(int delta)
    {
        if (!int.TryParse(IntervalBox.Text.Trim(), out var minutes))
            minutes = 60;   // 手输了非数字：步进先回到默认值，仍可在应用时校验拦截
        IntervalBox.Text = Math.Clamp(minutes + delta, 1, 480).ToString();
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var start = new TimeOnly(StartHourBox.SelectedIndex, StartMinuteBox.SelectedIndex * 5);
        var end = new TimeOnly(EndHourBox.SelectedIndex, EndMinuteBox.SelectedIndex * 5);
        if (start >= end)
        {
            MessageBox.Show(this, "开始时间须早于结束时间。", "你咋还不喝水啊");
            return;
        }
        if (!int.TryParse(IntervalBox.Text.Trim(), out var minutes) || minutes is < 1 or > 480)
        {
            MessageBox.Show(this, "间隔须为 1–480 的整数（分钟）。", "你咋还不喝水啊");
            return;
        }

        var mode = CappedRadio.IsChecked == true ? PersistenceMode.LoopCapped
            : EndlessRadio.IsChecked == true ? PersistenceMode.LoopEndless
            : PersistenceMode.Bounded;

        _apply(minutes, mode, start, end, EdgeValues[EdgeBox.SelectedIndex], SizeOptions[SizeBox.SelectedIndex].Diameter);
        Close();
    }
}

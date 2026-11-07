namespace WaterReminder.Engine;

/// <summary>4 次机会用尽后的坚持模式（用户设置）。</summary>
public enum PersistenceMode
{
    /// <summary>有界重试（默认）：放弃本轮，进入下一轮完整间隔。</summary>
    Bounded,

    /// <summary>循环唤醒·封顶：每 5 分钟重弹，6 次（30 分钟）后放弃。</summary>
    LoopCapped,

    /// <summary>循环唤醒·持续：每 5 分钟重弹，直到单击"我喝了"。</summary>
    LoopEndless,
}

/// <summary>
/// 提醒引擎：纯 C# 状态机，时间通过 <see cref="Tick"/> 注入，对外只输出事件（spec 的单一测试接缝）。
/// </summary>
public sealed class ReminderEngine
{
    private enum State
    {
        CountingDown,
        Reminding,
        RetryWaiting,
        LoopWakeup,
    }

    private static readonly TimeSpan IgnoreWindow = TimeSpan.FromSeconds(10);  // 弹出后无交互自动隐藏的宽限
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LoopDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RecordDebounce = TimeSpan.FromSeconds(3); // 连击防抖：双击不重复记录
    private const int MaxRetries = 3;   // 共 1 次初始 + 3 次重弹 = 4 次机会
    private const int MaxLoopPops = 6;  // 封顶模式：6 次 × 5 分钟 = 30 分钟

    private TimeSpan _interval;
    private PersistenceMode _mode;
    private State _state = State.CountingDown;
    private TimeSpan _now;
    private TimeSpan _nextReminderAt;
    private TimeSpan _shownAt;
    private TimeSpan _nextRetryAt;
    private int _retryCount;
    private int _loopPopCount;
    private bool _fromLoop;   // 当前 Reminding 是否来自循环唤醒
    private TimeSpan? _lastRecordedAt;

    public ReminderEngine(TimeSpan interval, PersistenceMode mode = PersistenceMode.Bounded)
    {
        _interval = interval;
        _mode = mode;
        _nextReminderAt = interval;
    }

    /// <summary>引擎对外输出的指令/状态事件，WPF 层与测试均在此订阅。</summary>
    public event Action<EngineEvent>? EventRaised;

    /// <summary>喂入单调流逝时间（距引擎启动），由真实计时器或测试假时钟驱动。</summary>
    public void Tick(TimeSpan elapsed)
    {
        _now = elapsed;
        switch (_state)
        {
            case State.CountingDown:
                if (elapsed >= _nextReminderAt)
                    EnterReminding(fromLoop: false);
                break;

            case State.Reminding:
                // 忽略（10 秒无交互）与右键同路径：隐藏 → 稍后重弹
                if (elapsed - _shownAt >= IgnoreWindow)
                    BeginWait();
                break;

            case State.RetryWaiting:
                if (elapsed >= _nextRetryAt)
                {
                    if (_retryCount < MaxRetries)
                    {
                        _retryCount++;
                        EnterReminding(fromLoop: false);
                    }
                    else if (_mode == PersistenceMode.Bounded)
                    {
                        GiveUp();
                    }
                    else
                    {
                        EnterLoop();
                    }
                }
                break;

            case State.LoopWakeup:
                if (elapsed >= _nextRetryAt)
                {
                    if (_mode == PersistenceMode.LoopCapped && _loopPopCount >= MaxLoopPops)
                        GiveUp();
                    else
                    {
                        _loopPopCount++;
                        EnterReminding(fromLoop: true);
                    }
                }
                break;
        }
    }

    /// <summary>
    /// 单击 = "我喝了"：任意状态下都记录一次并重开完整间隔（单击语义唯一：
    /// 倒计时/重试等待中单击即补录，挂起的重弹随之取消）。
    /// 3 秒内的重复单击视为同一次手势（防抖），不重复记录。
    /// </summary>
    public void Click()
    {
        if (_lastRecordedAt is { } last && _now - last < RecordDebounce)
            return;

        _state = State.CountingDown;
        _retryCount = 0;
        _loopPopCount = 0;
        _nextReminderAt = _now + _interval;
        _lastRecordedAt = _now;
        Raise(new DrinkRecorded(_now));
    }

    /// <summary>右键提醒 = "稍后提醒"：立即隐藏，稍后重弹。</summary>
    public void RightClick()
    {
        if (_state != State.Reminding)
            return;

        BeginWait();
    }

    /// <summary>修改提醒间隔，立即生效：无论当前处于倒计时/提醒/重试/循环何种状态，
    /// 一律重置为从当前时刻起算的完整新间隔倒计时（相当于"从 0 重新计时"）。
    /// 若此刻正在提醒弹出，先发 HideReminder 让 UI 收起提醒动画。</summary>
    public void SetInterval(TimeSpan interval)
    {
        _interval = interval;
        var wasReminding = _state == State.Reminding;
        _state = State.CountingDown;
        _retryCount = 0;
        _loopPopCount = 0;
        _nextReminderAt = _now + interval;
        if (wasReminding)
            Raise(new HideReminder());
    }

    /// <summary>切换坚持模式，立即生效：当前周期在下一个分岔点按新模式执行。</summary>
    public void SetMode(PersistenceMode mode) => _mode = mode;

    /// <summary>UI 投影：距下次提醒的剩余时间（仅倒计时状态有值）。</summary>
    public TimeSpan? NextReminderIn => _state == State.CountingDown ? _nextReminderAt - _now : null;

    /// <summary>UI 投影：当前是否处于提醒弹出状态。</summary>
    public bool IsReminding => _state == State.Reminding;

    private void EnterReminding(bool fromLoop)
    {
        _state = State.Reminding;
        _fromLoop = fromLoop;
        _shownAt = _now;
        // 首次弹出 = 既非循环重弹也非重试重弹；其余皆为 Again
        var kind = fromLoop || _retryCount > 0 ? ReminderKind.Again : ReminderKind.First;
        Raise(new ShowReminder(kind));
    }

    private void BeginWait()
    {
        Raise(new HideReminder());
        if (_fromLoop)
        {
            _state = State.LoopWakeup;
            _nextRetryAt = _now + LoopDelay;
        }
        else
        {
            _state = State.RetryWaiting;
            _nextRetryAt = _now + RetryDelay;
        }
    }

    private void EnterLoop()
    {
        _state = State.LoopWakeup;
        _loopPopCount = 0;
        _nextRetryAt = _now + LoopDelay;
    }

    /// <summary>放弃本轮：不记喝水，重置完整间隔进入下一轮。</summary>
    private void GiveUp()
    {
        _state = State.CountingDown;
        _retryCount = 0;
        _loopPopCount = 0;
        _nextReminderAt = _now + _interval;
    }

    private void Raise(EngineEvent @event) => EventRaised?.Invoke(@event);
}

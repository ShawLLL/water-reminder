namespace WaterReminder.Engine;

/// <summary>提醒引擎对外输出的全部事件。</summary>
public abstract record EngineEvent;

/// <summary>提醒弹出的类型：本轮首次弹出 vs 超时/稍后后的重弹（含坚持模式循环重弹）。</summary>
public enum ReminderKind
{
    /// <summary>本轮倒计时首次到期。</summary>
    First,

    /// <summary>忽略/稍后后的重弹，或坚持模式的循环重弹。</summary>
    Again,
}

/// <summary>弹提醒（进入 Reminding 状态）。Kind 供视图层区分首次/再次提醒选择不同呈现。</summary>
public sealed record ShowReminder(ReminderKind Kind) : EngineEvent;

/// <summary>隐藏提醒图标（右键"稍后"或忽略 5 秒）。</summary>
public sealed record HideReminder : EngineEvent;

/// <summary>记录一次喝水，At 为单击时刻（距引擎启动的流逝时间）。</summary>
public sealed record DrinkRecorded(TimeSpan At) : EngineEvent;

namespace WaterReminder.Engine;

/// <summary>提醒引擎对外输出的全部事件。</summary>
public abstract record EngineEvent;

/// <summary>弹提醒（进入 Reminding 状态）。</summary>
public sealed record ShowReminder : EngineEvent;

/// <summary>隐藏提醒图标（右键"稍后"或忽略 5 秒）。</summary>
public sealed record HideReminder : EngineEvent;

/// <summary>记录一次喝水，At 为单击时刻（距引擎启动的流逝时间）。</summary>
public sealed record DrinkRecorded(TimeSpan At) : EngineEvent;

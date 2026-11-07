using WaterReminder.Engine;

namespace WaterReminder.Engine.Tests;

public class ReminderEngineTests
{
    // 与引擎常量保持一致的行为参数（测试只断言外部行为，值变了两边一起改）
    private static readonly TimeSpan IgnoreWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LoopDelay = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 喂入"用尽 4 次机会"的完整忽略序列（弹 → 忽略窗口后隐藏 → 3 分钟重弹 ×4），
    /// 并喂到本该第 5 次重弹的分岔时刻；返回该分岔时刻。
    /// </summary>
    private static TimeSpan ExhaustFourChances(ReminderEngine engine, TimeSpan interval)
    {
        var t = interval;
        for (var i = 0; i < 4; i++)
        {
            engine.Tick(t);                     // 第 N 次弹出
            engine.Tick(t + IgnoreWindow);      // 忽略 → 自动隐藏
            t += IgnoreWindow + RetryDelay;     // 下一次重弹时刻
        }
        engine.Tick(t);                         // 本该第 5 次重弹 → 放弃 / 转循环唤醒
        return t;
    }

    [Fact]
    public void Countdown_reaches_interval_end_emits_ShowReminder()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(59));
        Assert.Empty(events);

        engine.Tick(TimeSpan.FromMinutes(60));
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void ShowReminder_kind_distinguishes_first_pop_from_repeats()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));                    // 首次弹出
        Assert.Equal(ReminderKind.First, Assert.IsType<ShowReminder>(Assert.Single(events)).Kind);

        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(60) + IgnoreWindow);     // 忽略 → 隐藏（HideReminder）
        engine.Tick(TimeSpan.FromMinutes(60) + IgnoreWindow + RetryDelay);  // 3 分钟后重弹
        Assert.Equal(ReminderKind.Again, Assert.Single(events.OfType<ShowReminder>()).Kind);

        // 点击记录后新一轮：kind 复位为 First
        engine.Click();
        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(63) + IgnoreWindow + TimeSpan.FromMinutes(60));
        Assert.Equal(ReminderKind.First, Assert.IsType<ShowReminder>(Assert.Single(events)).Kind);
    }

    [Fact]
    public void Loop_wakeup_repop_is_kind_again()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60), PersistenceMode.LoopEndless);
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        var t = ExhaustFourChances(engine, TimeSpan.FromMinutes(60));   // 用尽 4 次 → 转循环
        events.Clear();
        engine.Tick(t + LoopDelay);                                     // 循环唤醒重弹
        Assert.Equal(ReminderKind.Again, Assert.IsType<ShowReminder>(Assert.Single(events)).Kind);
    }

    [Fact]
    public void Click_while_reminding_records_drink_and_restarts_full_interval()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));                     // 弹提醒
        engine.Tick(TimeSpan.FromMinutes(60) + TimeSpan.FromSeconds(2)); // 弹出 2 秒内单击（10 秒忽略窗口内）
        events.Clear();
        engine.Click();

        var recorded = Assert.Single(events.OfType<DrinkRecorded>());
        Assert.Equal(TimeSpan.FromMinutes(60) + TimeSpan.FromSeconds(2), recorded.At);

        // 完整间隔重置：下次弹在 60分02秒 + 60分 = 120 分零 2 秒
        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(120) + TimeSpan.FromSeconds(1));
        Assert.Empty(events);
        engine.Tick(TimeSpan.FromMinutes(120) + TimeSpan.FromSeconds(2));
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void Interval_is_configurable()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(25));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(25));
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void SetInterval_during_countdown_takes_effect_immediately()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(10));
        engine.SetInterval(TimeSpan.FromMinutes(25));

        // 新间隔从修改时刻起算：下次弹在 10+25=35 分钟
        engine.Tick(TimeSpan.FromMinutes(34));
        Assert.Empty(events);
        engine.Tick(TimeSpan.FromMinutes(35));
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void SetInterval_during_retry_wait_resets_countdown_from_now()
    {
        // 用户点"稍后"进入重试等待期间改间隔：应立刻从当前时刻重新起算，而不是沿用旧流程
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));   // 弹提醒
        engine.RightClick();                      // 稍后 → RetryWaiting
        events.Clear();

        engine.SetInterval(TimeSpan.FromMinutes(25));
        Assert.False(engine.IsReminding);

        // 从修改时刻(60)起算新间隔：下次弹在 60+25=85
        engine.Tick(TimeSpan.FromMinutes(84));
        Assert.Empty(events.OfType<ShowReminder>());
        engine.Tick(TimeSpan.FromMinutes(85));
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void SetInterval_while_reminding_hides_reminder_and_resets()
    {
        // 提醒弹出期间改间隔：当前提醒收起，并从当前时刻重新起算新间隔
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));   // 弹提醒
        events.Clear();

        engine.SetInterval(TimeSpan.FromMinutes(25));
        Assert.IsType<HideReminder>(Assert.Single(events));   // 收起当前提醒
        Assert.False(engine.IsReminding);

        // 60+25=85 才再弹，而不是立刻
        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(84));
        Assert.Empty(events);
        engine.Tick(TimeSpan.FromMinutes(85));
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void RightClick_while_reminding_hides_and_repops_after_3_minutes()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));   // 弹提醒
        events.Clear();

        engine.RightClick();
        Assert.IsType<HideReminder>(Assert.Single(events));   // 图标立即隐藏

        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(63) - TimeSpan.FromSeconds(1));
        Assert.Empty(events.OfType<ShowReminder>());          // 3 分钟内不重弹
        engine.Tick(TimeSpan.FromMinutes(63));
        Assert.IsType<ShowReminder>(Assert.Single(events));   // 整 3 分钟重弹
    }

    [Fact]
    public void Ignored_reminder_hides_after_10_seconds_and_repops_after_3_minutes()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));                          // 弹提醒
        events.Clear();

        engine.Tick(TimeSpan.FromMinutes(60) + TimeSpan.FromSeconds(9)); // 9 秒：还在忽略窗口内
        Assert.Empty(events);

        engine.Tick(TimeSpan.FromMinutes(60) + IgnoreWindow);           // 10 秒：自动隐藏
        Assert.IsType<HideReminder>(Assert.Single(events));

        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(60) + IgnoreWindow + RetryDelay);
        Assert.IsType<ShowReminder>(Assert.Single(events));             // 隐藏后 3 分钟重弹
    }

    [Fact]
    public void All_four_chances_ignored_gives_up_until_next_full_interval()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        var interval = TimeSpan.FromMinutes(60);
        var giveUpAt = ExhaustFourChances(engine, interval);

        Assert.Equal(4, events.OfType<ShowReminder>().Count());  // 恰好 4 次机会，没有第 5 弹
        Assert.Empty(events.OfType<DrinkRecorded>());            // 全程忽略，不记喝水

        // 放弃后按完整间隔进入下一轮：下一次弹在放弃时刻 + 60 分钟
        events.Clear();
        engine.Tick(giveUpAt + interval - TimeSpan.FromSeconds(1));
        Assert.Empty(events.OfType<ShowReminder>());
        engine.Tick(giveUpAt + interval);
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void Click_during_repop_records_and_resets_retry_count()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));   // pop1
        engine.RightClick();                     // 稍后 → 隐藏

        var repopAt = TimeSpan.FromMinutes(60) + RetryDelay;
        engine.Tick(repopAt);                    // pop2（第 1 次重弹）
        events.Clear();
        engine.Tick(repopAt + TimeSpan.FromSeconds(2));
        engine.Click();                          // 重弹中单击"我喝了"

        Assert.Single(events.OfType<DrinkRecorded>());
        Assert.Empty(events.OfType<ShowReminder>());   // 单击后不再弹

        // 重试计数已重置：下一轮忽略后仍有重弹机会
        var nextRoundAt = repopAt + TimeSpan.FromSeconds(2) + TimeSpan.FromMinutes(60);
        engine.Tick(nextRoundAt);                // 下一轮 pop
        events.Clear();
        engine.Tick(nextRoundAt + IgnoreWindow);                 // 忽略 → 隐藏
        engine.Tick(nextRoundAt + IgnoreWindow + RetryDelay);    // 重弹（计数已重置的证明）
        Assert.Single(events.OfType<ShowReminder>());
    }

    [Fact]
    public void Click_during_countdown_records_drink_and_restarts_full_interval()
    {
        // 补录：没弹提醒时单击（如刚喝完回来）也记录，并从单击时刻重开完整间隔
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(10));
        engine.Click();

        var recorded = Assert.Single(events.OfType<DrinkRecorded>());
        Assert.Equal(TimeSpan.FromMinutes(10), recorded.At);

        events.Clear();
        engine.Tick(TimeSpan.FromMinutes(70) - TimeSpan.FromSeconds(1));
        Assert.Empty(events);
        engine.Tick(TimeSpan.FromMinutes(70));   // 10+60：从补录时刻起算的完整间隔后才弹
        Assert.IsType<ShowReminder>(Assert.Single(events));
    }

    [Fact]
    public void Click_during_retry_wait_records_and_cancels_pending_repop()
    {
        // 重试等待中补录：喝了就是喝了，挂起的重弹应取消
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(60));   // pop1
        engine.RightClick();                     // 稍后 → 3 分钟后本该重弹
        events.Clear();

        engine.Tick(TimeSpan.FromMinutes(61));
        engine.Click();                          // 等待期间补录
        Assert.Single(events.OfType<DrinkRecorded>());

        engine.Tick(TimeSpan.FromMinutes(63));   // 本该重弹的时刻：不再弹
        Assert.Empty(events.OfType<ShowReminder>());

        engine.Tick(TimeSpan.FromMinutes(121));  // 61+60：从补录时刻起算的完整间隔后才弹
        Assert.Single(events.OfType<ShowReminder>());
    }

    [Fact]
    public void Double_click_records_only_once()
    {
        // 防抖：一次手势的连击（双击）只记一次，防止补录出假数据
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        engine.Tick(TimeSpan.FromMinutes(10));
        engine.Click();
        engine.Tick(TimeSpan.FromMinutes(10) + TimeSpan.FromMilliseconds(300));
        engine.Click();

        Assert.Single(events.OfType<DrinkRecorded>());
    }

    [Fact]
    public void Endless_mode_loops_every_5_minutes_after_chances_exhausted()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60), PersistenceMode.LoopEndless);
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        var interval = TimeSpan.FromMinutes(60);
        var loopStart = ExhaustFourChances(engine, interval);

        // 循环唤醒：弹 → 10 秒忽略隐藏 → 5 分钟后重弹，不设上限
        events.Clear();
        var loopPop1 = loopStart + LoopDelay;
        engine.Tick(loopPop1);
        Assert.Single(events.OfType<ShowReminder>());
        engine.Tick(loopPop1 + IgnoreWindow);   // 忽略 → 隐藏
        events.Clear();

        var loopPop2 = loopPop1 + IgnoreWindow + LoopDelay;
        engine.Tick(loopPop2);
        Assert.Single(events.OfType<ShowReminder>());
        engine.Tick(loopPop2 + IgnoreWindow);   // 忽略 → 隐藏
        events.Clear();

        // 循环重弹中单击 → 记录 + 完整间隔
        var loopPop3 = loopPop2 + IgnoreWindow + LoopDelay;
        engine.Tick(loopPop3);
        events.Clear();
        engine.Tick(loopPop3 + TimeSpan.FromSeconds(2));
        engine.Click();
        Assert.Single(events.OfType<DrinkRecorded>());

        events.Clear();
        engine.Tick(loopPop3 + TimeSpan.FromSeconds(2) + TimeSpan.FromMinutes(60));
        Assert.Single(events.OfType<ShowReminder>());   // 完整间隔后再弹，而非 5 分钟
    }

    [Fact]
    public void Capped_mode_gives_up_after_exactly_6_loop_pops()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60), PersistenceMode.LoopCapped);
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        var interval = TimeSpan.FromMinutes(60);
        var t0 = ExhaustFourChances(engine, interval);

        // 6 次循环重弹（弹 → 10s 忽略隐藏 → 5min）
        for (var i = 0; i < 6; i++)
        {
            var pop = t0 + LoopDelay;
            engine.Tick(pop);
            engine.Tick(pop + IgnoreWindow);
            t0 = pop + IgnoreWindow;
        }

        Assert.Equal(10, events.OfType<ShowReminder>().Count());   // 4 次机会 + 6 次循环
        Assert.Empty(events.OfType<DrinkRecorded>());

        // 第 7 次循环不再弹（封顶放弃），直到完整间隔后进入下一轮
        events.Clear();
        var branchAt = t0 + LoopDelay;
        engine.Tick(branchAt);
        Assert.Empty(events.OfType<ShowReminder>());
        engine.Tick(branchAt + TimeSpan.FromMinutes(60));
        Assert.Single(events.OfType<ShowReminder>());
    }

    [Fact]
    public void SetMode_takes_effect_in_current_cycle()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));   // 默认有界重试
        var events = new List<EngineEvent>();
        engine.EventRaised += events.Add;

        // 用尽前 3 次机会，第 4 次机会（pop4）正挂着
        var interval = TimeSpan.FromMinutes(60);
        var t = interval;
        for (var i = 0; i < 3; i++)
        {
            engine.Tick(t);
            engine.Tick(t + IgnoreWindow);
            t += IgnoreWindow + RetryDelay;
        }
        engine.Tick(t);   // pop4

        // 第 4 次机会还挂着时切换到持续模式 → 本周期在分岔点按新模式走（不放弃）
        engine.SetMode(PersistenceMode.LoopEndless);
        engine.Tick(t + IgnoreWindow);                            // hide4
        events.Clear();
        engine.Tick(t + IgnoreWindow + RetryDelay);               // 分岔点：进循环而非放弃
        Assert.Empty(events.OfType<ShowReminder>());
        engine.Tick(t + IgnoreWindow + RetryDelay + LoopDelay);   // 5 分钟后循环重弹
        Assert.Single(events.OfType<ShowReminder>());
    }

    [Fact]
    public void NextReminderIn_reports_remaining_countdown_for_ui()
    {
        var engine = new ReminderEngine(TimeSpan.FromMinutes(60));

        engine.Tick(TimeSpan.FromMinutes(10));
        Assert.Equal(TimeSpan.FromMinutes(50), engine.NextReminderIn);

        engine.Tick(TimeSpan.FromMinutes(60));
        Assert.True(engine.IsReminding);
        Assert.Null(engine.NextReminderIn);
    }
}

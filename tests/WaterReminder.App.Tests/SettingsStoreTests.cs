using System.IO;
using WaterReminder.Engine;

namespace WaterReminder.App.Tests;

/// <summary>首次运行判定的接缝：SettingsStore（注入目录路径）。无设置文件 = 全新安装 = 未完成首次设置。</summary>
public class SettingsStoreTests : IDisposable
{
    private readonly string _dir;

    public SettingsStoreTests()
    {
        // 隔离的临时目录，不碰真实 %APPDATA%
        _dir = Path.Combine(Path.GetTempPath(), "waterreminder-tests-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void NoSettingsFile_IsFirstRun()
    {
        var store = new SettingsStore(_dir);

        var settings = store.Load();

        Assert.False(settings.SetupCompleted);
    }

    [Fact]
    public void SetupCompleted_RoundtripsThroughSave()
    {
        var store = new SettingsStore(_dir);

        store.Save(new Settings(90, PersistenceMode.LoopEndless, DockEdge.Left, SetupCompleted: true));
        var loaded = store.Load();

        Assert.True(loaded.SetupCompleted);
        Assert.Equal(90, loaded.IntervalMinutes);
        Assert.Equal(PersistenceMode.LoopEndless, loaded.Mode);
        Assert.Equal(DockEdge.Left, loaded.Edge);
    }

    [Fact]
    public void ActiveHours_RoundtripsThroughSave()
    {
        var store = new SettingsStore(_dir);

        store.Save(new Settings(ActiveStart: new TimeOnly(8, 30), ActiveEnd: new TimeOnly(22, 0)));
        var loaded = store.Load();

        Assert.Equal(new TimeOnly(8, 30), loaded.EffectiveActiveStart);
        Assert.Equal(new TimeOnly(22, 0), loaded.EffectiveActiveEnd);
    }

    [Fact]
    public void OldSettingsFile_MissingActiveHours_FallsBackTo9To21()
    {
        // v0.2 的 settings.json 没有时段字段：回落默认 09:00–21:00
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            """{ "IntervalMinutes": 45, "Mode": "Bounded", "Edge": "Right", "SetupCompleted": true }""");
        var store = new SettingsStore(_dir);

        var settings = store.Load();

        Assert.Equal(new TimeOnly(9, 0), settings.EffectiveActiveStart);
        Assert.Equal(new TimeOnly(21, 0), settings.EffectiveActiveEnd);
    }

    [Fact]
    public void OldSettingsFile_MissingSetupCompletedField_FallsBackToFalse()
    {
        // 旧版本 settings.json 没有 SetupCompleted 字段：视作未完成引导（再引导一次），不崩溃
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            """{ "IntervalMinutes": 45, "Mode": "Bounded", "Edge": "Right" }""");
        var store = new SettingsStore(_dir);

        var settings = store.Load();

        Assert.False(settings.SetupCompleted);
        Assert.Equal(45, settings.IntervalMinutes);
    }


    [Fact]
    public void Load_CorruptFile_FallsBackToFirstRunDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ 这不是 JSON");
        var store = new SettingsStore(_dir);

        var settings = store.Load();

        Assert.False(settings.SetupCompleted);
        Assert.Equal(60, settings.IntervalMinutes);
    }

    [Fact]
    public void Save_WhenFileLocked_ReturnsFalseInsteadOfThrowing()
    {
        // C 盘锁死/文件被杀软占用场景：写不进去可以丢设置，但绝不能崩进程
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{}");
        using var lockHandle = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var store = new SettingsStore(_dir);

        var saved = store.Save(new Settings());

        Assert.False(saved);
    }

    [Fact]
    public void Load_WhenFileLocked_FallsBackToDefaults()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{}");
        using var lockHandle = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var store = new SettingsStore(_dir);

        var settings = store.Load();

        Assert.Equal(60, settings.IntervalMinutes);
    }
}

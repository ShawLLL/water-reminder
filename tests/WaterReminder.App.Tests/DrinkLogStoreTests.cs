using System.IO;

namespace WaterReminder.App.Tests;

/// <summary>喝水记录存储：目录可注入（便携模式的数据根目录），写入落在注入目录内，不碰 %APPDATA%。</summary>
public class DrinkLogStoreTests : IDisposable
{
    private readonly string _dir;

    public DrinkLogStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "waterreminder-tests-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Append_ThenLoad_RoundtripsWithinInjectedDirectory()
    {
        var store = new DrinkLogStore(_dir);
        var at = new DateTime(2026, 11, 7, 14, 30, 0);

        Assert.True(store.Append(at));
        var times = store.Load(day: at.Date);

        Assert.Single(times);
        Assert.Equal(at, times[0]);
        Assert.True(File.Exists(Path.Combine(_dir, "2026-11-07.json")));
    }

    [Fact]
    public void Append_WhenDirectoryUnwritable_ReturnsFalseInsteadOfThrowing()
    {
        // 注入路径是一个「文件」而非目录：CreateDirectory 必抛 IOException，
        // 模拟磁盘满/无权限场景——返回 false，不崩进程
        var fileNotDir = Path.Combine(_dir, "blocked");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(fileNotDir, "x");
        var store = new DrinkLogStore(Path.Combine(fileNotDir, "logs"));

        Assert.False(store.Append(DateTime.Now));
    }
}

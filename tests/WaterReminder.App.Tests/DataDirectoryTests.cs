using System.IO;

namespace WaterReminder.App.Tests;

/// <summary>
/// 便携模式数据目录解析：
/// 1) exe 旁已有 data\ → 用它（空文件夹也行，没有记录自然走首启引导）；
/// 2) 没有 data\ 但 %APPDATA% 有旧数据 → 自动创建 data\ 并把旧数据复制过去（原件保留）；
/// 3) 全新用户 → 自动创建 data\；
/// 4) exe 目录只读（如 Program Files）创建失败 → 回退 %APPDATA%\WaterReminder。
/// </summary>
public class DataDirectoryTests : IDisposable
{
    private readonly string _root;
    private readonly string _exeDir;
    private readonly string _appData;

    public DataDirectoryTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "waterreminder-tests-" + Guid.NewGuid().ToString("N"));
        _exeDir = Path.Combine(_root, "exe");
        _appData = Path.Combine(_root, "appdata");
        Directory.CreateDirectory(_exeDir);
        Directory.CreateDirectory(_appData);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string PortableDir => Path.Combine(_exeDir, "data");
    private string LegacyDir => Path.Combine(_appData, "WaterReminder");

    [Fact]
    public void DataFolderNextToExe_Wins()
    {
        Directory.CreateDirectory(PortableDir);

        var resolved = DataDirectory.Resolve(_exeDir, _appData);

        Assert.Equal(PortableDir, resolved);
    }

    [Fact]
    public void FreshUser_PortableFolderIsCreatedAutomatically()
    {
        var resolved = DataDirectory.Resolve(_exeDir, _appData);

        Assert.Equal(PortableDir, resolved);
        Assert.True(Directory.Exists(PortableDir));
    }

    [Fact]
    public void LegacyAppData_IsMigratedIntoNewPortableFolder_OriginalsKept()
    {
        // 老用户：%APPDATA%\WaterReminder 已有设置和两天喝水记录
        Directory.CreateDirectory(Path.Combine(LegacyDir, "logs"));
        File.WriteAllText(Path.Combine(LegacyDir, "settings.json"), "{ \"IntervalMinutes\": 45 }");
        File.WriteAllText(Path.Combine(LegacyDir, "logs", "2026-11-06.json"), "[ ]");
        File.WriteAllText(Path.Combine(LegacyDir, "logs", "2026-11-07.json"), "[ ]");

        var resolved = DataDirectory.Resolve(_exeDir, _appData);

        Assert.Equal(PortableDir, resolved);
        // 已搬进便携目录
        Assert.True(File.Exists(Path.Combine(PortableDir, "settings.json")));
        Assert.True(File.Exists(Path.Combine(PortableDir, "logs", "2026-11-06.json")));
        Assert.True(File.Exists(Path.Combine(PortableDir, "logs", "2026-11-07.json")));
        // 原件保留（用户确认无碍后可自行删除）
        Assert.True(File.Exists(Path.Combine(LegacyDir, "settings.json")));
        Assert.True(File.Exists(Path.Combine(LegacyDir, "logs", "2026-11-06.json")));
    }

    [Fact]
    public void ReadOnlyExeDir_FallsBackToAppData()
    {
        // exe 目录只读场景用「data 是文件不是目录」模拟：CreateDirectory 必抛 IOException
        File.WriteAllText(PortableDir, "x");

        var resolved = DataDirectory.Resolve(_exeDir, _appData);

        Assert.Equal(LegacyDir, resolved);
    }

    [Fact]
    public void MigrationFailure_CleansUpHalfMigratedFolder_AndFallsBackToAppData()
    {
        // 旧数据存在但 settings.json 被占用：复制中途失败 → 不留半成品 data\，回退 %APPDATA%
        Directory.CreateDirectory(LegacyDir);
        var lockedFile = Path.Combine(LegacyDir, "settings.json");
        File.WriteAllText(lockedFile, "{}");
        using var lockHandle = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var resolved = DataDirectory.Resolve(_exeDir, _appData);

        Assert.Equal(LegacyDir, resolved);
        Assert.False(Directory.Exists(PortableDir));
    }
}

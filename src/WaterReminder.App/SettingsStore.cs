using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using WaterReminder.Engine;

namespace WaterReminder.App;

/// <summary>应用设置。间隔单位为分钟，默认 60；坚持模式默认有界重试；悬浮框默认贴右缘；
/// 提醒时段默认 09:00–21:00（时段外冻结倒计时）；SetupCompleted=false 表示尚未走过首次引导。</summary>
public sealed record Settings(
    int IntervalMinutes = 60,
    PersistenceMode Mode = PersistenceMode.Bounded,
    DockEdge Edge = DockEdge.Right,
    bool SetupCompleted = false,
    TimeOnly? ActiveStart = null,
    TimeOnly? ActiveEnd = null,
    int BallSize = 52)
{
    /// <summary>提醒时段起点（null = 默认 09:00；可空保证旧版 json 缺字段时回落默认值）。</summary>
    [JsonIgnore]
    public TimeOnly EffectiveActiveStart => ActiveStart ?? new TimeOnly(9, 0);

    /// <summary>提醒时段终点（null = 默认 21:00）。</summary>
    [JsonIgnore]
    public TimeOnly EffectiveActiveEnd => ActiveEnd ?? new TimeOnly(21, 0);
}

/// <summary>设置持久化：%APPDATA%\WaterReminder\settings.json（目录可注入以便测试），损坏时回退默认。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _directoryPath;

    /// <summary>目录缺省为 %APPDATA%\WaterReminder；测试注入隔离目录。</summary>
    public SettingsStore(string? directoryPath = null)
    {
        _directoryPath = directoryPath
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WaterReminder");
    }

    private string FilePath => Path.Combine(_directoryPath, "settings.json");

    public Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOptions) ?? new Settings();
        }
        catch (JsonException)
        {
            // 文件损坏：回退默认值，下次保存时覆盖修复
        }
        catch (IOException)
        {
            // 文件被占用/磁盘异常：回退默认值，不崩进程
        }
        catch (UnauthorizedAccessException)
        {
            // 目录无权限（如锁死的 C 盘）：回退默认值，不崩进程
        }
        return new Settings();
    }

    /// <summary>保存设置。返回是否真正落盘；磁盘满/无权限/被占用时返回 false，不抛异常崩进程。</summary>
    public bool Save(Settings settings)
    {
        try
        {
            Directory.CreateDirectory(_directoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}

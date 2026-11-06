using System.IO;
using System.Text.Json;

namespace WaterReminder.App;

/// <summary>
/// 喝水记录持久化：每天一个文件 %APPDATA%\WaterReminder\logs\yyyy-MM-dd.json（时间字符串数组）。
/// 写入失败降级（跳过本次，不崩溃）。
/// </summary>
public sealed class DrinkLogStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string DirectoryPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WaterReminder", "logs");

    private static string FileFor(DateTime day) =>
        Path.Combine(DirectoryPath, day.ToString("yyyy-MM-dd") + ".json");

    /// <summary>记录一次喝水（墙钟时间，由 App 在收到引擎 DrinkRecorded 事件时调用）。</summary>
    public void Append(DateTime at)
    {
        try
        {
            var times = Load(day: at.Date).ToList();
            times.Add(at);
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FileFor(at.Date), JsonSerializer.Serialize(times, JsonOptions));
        }
        catch (IOException)
        {
            // 磁盘满/文件被占用：跳过本次记录，不影响提醒主流程
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>读取某天的喝水记录（默认今天），文件不存在返回空。</summary>
    public IReadOnlyList<DateTime> Load(DateTime? day = null)
    {
        var date = (day ?? DateTime.Now).Date;
        try
        {
            if (File.Exists(FileFor(date)))
                return JsonSerializer.Deserialize<List<DateTime>>(File.ReadAllText(FileFor(date))) ?? [];
        }
        catch (IOException)
        {
        }
        catch (JsonException)
        {
            // 当天文件损坏：视为无记录，下次 Append 会重写修复
        }
        catch (UnauthorizedAccessException)
        {
        }
        return [];
    }
}

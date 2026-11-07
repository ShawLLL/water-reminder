using System.IO;
using System.Text.Json;

namespace WaterReminder.App;

/// <summary>
/// 喝水记录持久化：每天一个文件 <数据根目录>\logs\yyyy-MM-dd.json（时间字符串数组），
/// 数据根目录由 <see cref="DataDirectory"/> 解析（便携模式优先 exe 旁 data\，否则 %APPDATA%）。
/// 写入走临时文件再原子替换，进程中断不会留下半份 JSON；读取遇损坏文件时隔离（改名 .corrupt 保留）
/// 而不是覆盖。Append 返回是否真正落盘，UI 只有成功才给正反馈。
/// </summary>
public sealed class DrinkLogStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _directoryPath;

    /// <summary>目录缺省为 %APPDATA%\WaterReminder\logs；App 传入便携模式解析出的 logs 目录，测试注入隔离目录。</summary>
    public DrinkLogStore(string? directoryPath = null)
    {
        _directoryPath = directoryPath
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WaterReminder", "logs");
    }

    private string FileFor(DateTime day) =>
        Path.Combine(_directoryPath, day.ToString("yyyy-MM-dd") + ".json");

    /// <summary>记录一次喝水（墙钟时间，由 App 在收到引擎 DrinkRecorded 事件时调用）。返回是否写入成功。</summary>
    public bool Append(DateTime at)
    {
        try
        {
            var times = Load(day: at.Date).ToList();
            times.Add(at);
            Directory.CreateDirectory(_directoryPath);

            // 原子写入：先写同目录临时文件，再替换正式文件，中断最坏只留 .tmp 残件
            var target = FileFor(at.Date);
            var temp = target + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(times, JsonOptions));
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (IOException)
        {
            return false;   // 磁盘满/被占用：由 App 给非阻断错误提示，计数不增加
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>读取某天的喝水记录（默认今天），文件不存在返回空。损坏文件改名隔离后按空处理（原文件保留）。</summary>
    public IReadOnlyList<DateTime> Load(DateTime? day = null)
    {
        var date = (day ?? DateTime.Now).Date;
        var path = FileFor(date);
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<List<DateTime>>(File.ReadAllText(path)) ?? [];
        }
        catch (JsonException)
        {
            IsolateCorrupt(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return [];
    }

    /// <summary>损坏文件隔离：改名保留现场，不覆盖、不删除，避免把"损坏"误当"空记录"。</summary>
    private static void IsolateCorrupt(string path)
    {
        try
        {
            var backup = Path.ChangeExtension(path, ".corrupt.json");
            if (!File.Exists(backup))
                File.Move(path, backup);
        }
        catch (IOException)
        {
            // 隔离失败就算了：读取仍按空处理，但不会覆盖原文件
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

using System.IO;

namespace WaterReminder.App;

/// <summary>
/// 数据根目录解析（便携模式）：
/// 1) exe 旁已有 <c>data\</c> → 用它（空文件夹也行：没有记录自然走首启引导）；
/// 2) 没有 <c>data\</c> 但 %APPDATA% 有旧数据 → 自动创建 <c>data\</c> 并把旧数据复制过去（原件保留作备份）；
/// 3) 全新用户 → 自动创建 <c>data\</c>，数据从此跟着 exe 走，不碰 C 盘；
/// 4) exe 目录只读（如 Program Files）创建/迁移失败 → 清理半成品后回退 %APPDATA%\WaterReminder。
/// </summary>
public static class DataDirectory
{
    private static readonly Lazy<string> _current = new(ResolveCurrent);

    /// <summary>当前进程的数据根目录（首次访问时解析一次并缓存）。</summary>
    public static string Current => _current.Value;

    /// <summary>解析逻辑（可测试）：便携目录优先，缺则自动创建并迁移旧数据，失败回退 %APPDATA%。</summary>
    public static string Resolve(string exeDir, string appDataBase)
    {
        var portable = Path.Combine(exeDir, "data");
        if (Directory.Exists(portable))
            return portable;

        var legacy = Path.Combine(appDataBase, "WaterReminder");
        try
        {
            Directory.CreateDirectory(portable);
            if (Directory.Exists(legacy))
                CopyLegacyData(legacy, portable);
            return portable;
        }
        catch (IOException)
        {
            return CleanupAndFallback(portable, legacy);
        }
        catch (UnauthorizedAccessException)
        {
            return CleanupAndFallback(portable, legacy);
        }
    }

    /// <summary>把 %APPDATA% 旧数据复制进便携目录（settings.json + logs\，原件保留）。</summary>
    private static void CopyLegacyData(string legacyDir, string portableDir)
    {
        foreach (var file in Directory.GetFiles(legacyDir))
            File.Copy(file, Path.Combine(portableDir, Path.GetFileName(file)), overwrite: false);

        var legacyLogs = Path.Combine(legacyDir, "logs");
        if (Directory.Exists(legacyLogs))
        {
            var portableLogs = Path.Combine(portableDir, "logs");
            Directory.CreateDirectory(portableLogs);
            foreach (var file in Directory.GetFiles(legacyLogs))
                File.Copy(file, Path.Combine(portableLogs, Path.GetFileName(file)), overwrite: false);
        }
    }

    /// <summary>迁移中途失败：便携目录是本次新建的半成品，删掉以免下次启动误用；回退旧位置。</summary>
    private static string CleanupAndFallback(string portable, string legacy)
    {
        try
        {
            if (Directory.Exists(portable))
                Directory.Delete(portable, recursive: true);
        }
        catch (IOException)
        {
            // 删不掉就留着：里面最多是半份复制件，下次启动会优先用它——仍比崩进程好
        }
        catch (UnauthorizedAccessException)
        {
        }
        return legacy;
    }

    private static string ResolveCurrent()
    {
        // 单文件发布下 AppContext.BaseDirectory 指向临时解压目录，真实 exe 位置要取 ProcessPath
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Resolve(exeDir, appData);
    }
}

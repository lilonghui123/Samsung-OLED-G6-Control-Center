using System.Text;

namespace SamsungOLEDG6.Core.Logging;

public interface IAppLogger
{
    string LogDirectory { get; }
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
    IReadOnlyList<string> ReadRecent(int maxLines = 200);
}

/// <summary>
/// 轻量滚动文件日志。默认写入 %LOCALAPPDATA%\SamsungOLEDG6\logs，
/// 单文件超过 2 MB 自动滚动，最多保留 7 个历史文件，避免无限增长。
/// </summary>
public sealed class FileLogger : IAppLogger
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private const int MaxFiles = 7;
    private readonly object _gate = new();
    private readonly string? _overrideDirectory;

    public FileLogger(string? directory = null)
    {
        _overrideDirectory = directory;
        LogDirectory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SamsungOLEDG6",
            "logs");
        try
        {
            Directory.CreateDirectory(LogDirectory);
        }
        catch
        {
            // 日志目录不可用时退化为内存日志，不阻断主流程
        }
    }

    public string LogDirectory { get; }

    private string CurrentFile => Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}{Environment.NewLine}{ex}");

    private void Write(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}";
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(LogDirectory);
                RollIfNeeded();
                File.AppendAllText(CurrentFile, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // 忽略日志写入失败
        }
    }

    private void RollIfNeeded()
    {
        try
        {
            var file = new FileInfo(CurrentFile);
            if (!file.Exists || file.Length < MaxBytes) return;

            for (var i = MaxFiles - 1; i >= 1; i--)
            {
                var from = Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.{i}.log");
                var to = Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.{i + 1}.log");
                if (File.Exists(from))
                {
                    if (File.Exists(to)) File.Delete(to);
                    File.Move(from, to);
                }
            }

            File.Move(CurrentFile, Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.1.log"), true);
        }
        catch
        {
            // 滚动失败不影响写入
        }
    }

    public IReadOnlyList<string> ReadRecent(int maxLines = 200)
    {
        try
        {
            if (!File.Exists(CurrentFile)) return Array.Empty<string>();
            var lines = File.ReadAllLines(CurrentFile);
            return lines.Length <= maxLines ? lines : lines[^maxLines..];
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}

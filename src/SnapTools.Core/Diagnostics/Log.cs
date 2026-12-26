using System.Diagnostics;
using System.Text;

namespace SnapTools.Core.Diagnostics;

public enum LogLevel { Debug, Info, Warn, Error }

/// <summary>
/// Registro local mínimo: archivo rotativo + salida de depuración. Nunca registra contenido
/// de capturas, texto de OCR ni títulos de ventana a nivel Info.
/// </summary>
public static class Log
{
    private const long MaxFileBytes = 2 * 1024 * 1024;
    private const int MaxAttempts = 10;
    private const int SharingViolation = unchecked((int)0x80070020);
    private static readonly Lock s_lock = new();
    private static string? s_path;

    public static LogLevel MinimumLevel { get; set; } = LogLevel.Info;

    public static string? FilePath => s_path;

    public static void Initialize(string directory)
    {
        s_path = Path.Combine(directory, "snaptools.log");
        try
        {
            Directory.CreateDirectory(directory);
            var fi = new FileInfo(s_path);
            if (fi.Exists && fi.Length > MaxFileBytes)
            {
                File.Move(s_path, Path.Combine(directory, "snaptools.old.log"), overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Otro proceso puede estar escribiendo o falta el permiso: seguimos con lo que haya.
        }
    }

    public static void Debug(string message) => Write(LogLevel.Debug, message);
    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Warn(string message) => Write(LogLevel.Warn, message);
    public static void Error(string message, Exception? ex = null) =>
        Write(LogLevel.Error, ex is null ? message : $"{message}: {ex}");

    private static void Write(LogLevel level, string message)
    {
        if (level < MinimumLevel) return;
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{Environment.CurrentManagedThreadId}] {message}";
        System.Diagnostics.Debug.WriteLine(line);
        if (s_path is null) return;
        lock (s_lock)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.AppendAllText(s_path, line + Environment.NewLine, Encoding.UTF8);
                    return;
                }
                catch (IOException ex) when (ex.HResult == SharingViolation && attempt < MaxAttempts)
                {
                    Thread.Sleep(5); // el residente y el editor comparten el archivo: escribe el otro
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return; // el registro nunca debe tumbar la aplicación
                }
            }
        }
    }
}

/// <summary>Medición de tiempos para los presupuestos de rendimiento.</summary>
public readonly struct PerfTimer
{
    private readonly long _start;
    private PerfTimer(long start) => _start = start;

    public static PerfTimer Start() => new(Stopwatch.GetTimestamp());

    public static PerfTimer FromTimestamp(long timestamp) => new(timestamp);

    public long StartTimestamp => _start;

    public double ElapsedMs => Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
}

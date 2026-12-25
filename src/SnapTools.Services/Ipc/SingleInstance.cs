using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using SnapTools.Core.Diagnostics;

namespace SnapTools.Services.Ipc;

/// <summary>
/// Instancia única del proceso residente: mutex con nombre por sesión y una named pipe
/// por la que un segundo lanzamiento (p. ej. "SnapTools.exe --capture region") envía sus argumentos.
/// La pipe es CurrentUserOnly: ningún otro usuario de la máquina puede enviar órdenes.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    private static string UserKey { get; } =
        (WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName).Replace('-', '_');

    private static string MutexName => $@"Local\SnapTools.Resident.{UserKey}";

    private static string PipeName => $"SnapTools.Commands.{UserKey}";

    /// <summary>Devuelve la instancia si somos el primer proceso residente; null si ya hay otro.</summary>
    public static SingleInstance? TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (createdNew) return new SingleInstance(mutex);
        mutex.Dispose();
        return null;
    }

    /// <summary>Hay un residente en marcha, de esta copia o de otra.</summary>
    public static bool IsRunning
    {
        get
        {
            if (!Mutex.TryOpenExisting(MutexName, out var primary)) return false;
            primary.Dispose();
            return true;
        }
    }

    /// <summary>Devuelve false si no hay ningún residente en marcha o no responde a tiempo.</summary>
    public static bool SendToPrimary(string[] args, int timeoutMs = 3000)
    {
        try
        {
            // Sin residente no hay a quién esperar: se bloquearía el editor hasta agotar el tiempo.
            if (!IsRunning) return false;

            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(timeoutMs);
            var payload = Encoding.UTF8.GetBytes(string.Join('\n', args));
            client.Write(payload);
            client.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"No se pudo contactar con la instancia principal: {ex.Message}");
            return false;
        }
    }

    /// <summary>Escucha órdenes en segundo plano; <paramref name="onCommand"/> se invoca desde otro hilo.</summary>
    public void StartListening(Action<string[]> onCommand)
    {
        var token = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var text = await reader.ReadToEndAsync(token);
                    var args = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    onCommand(args);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warn($"Error en la pipe de órdenes: {ex.Message}");
                    await Task.Delay(500, CancellationToken.None);
                }
            }
        }, token);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex.Dispose();
    }
}

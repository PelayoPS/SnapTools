using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Imaging;

namespace SnapTools.Services.Ipc;

/// <summary>
/// Canal residente → proceso del editor (ADR-011). El residente crea la pipe y lanza el editor
/// por adelantado; al confirmar la captura envía la imagen, y si se cancela envía "cancelar".
/// Formato: "STIM" · versión · tipo · ancho · alto · long. JSON · JSON(CaptureInfo) · píxeles BGRA.
/// </summary>
public static class ImageChannel
{
    private const int Magic = 0x4D495453; // "STIM"
    private const int Version = 1;
    private const int KindImage = 1;
    private const int KindCancel = 2;

    /// <summary>
    /// El residente crea la pipe antes de lanzar el editor. Si no está, es que ya ha cancelado (Esc nada
    /// más abrir el overlay) o ha terminado: no hay nada que esperar.
    /// </summary>
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(2);

    public static string NewPipeName() => $"SnapTools.Editor.{Guid.NewGuid():N}";

    /// <summary>Lado del residente.</summary>
    public sealed class Server : IDisposable
    {
        private readonly NamedPipeServerStream _pipe;
        private readonly Task _connected;

        public Server(string pipeName)
        {
            _pipe = new NamedPipeServerStream(pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, 1 << 20);
            _connected = _pipe.WaitForConnectionAsync();
        }

        public async Task SendImageAsync(PixelBuffer image, CaptureInfo info, TimeSpan timeout)
        {
            await _connected.WaitAsync(timeout);
            var json = JsonSerializer.SerializeToUtf8Bytes(info, CaptureInfoJsonContext.Default.CaptureInfo);
            var header = new byte[24];
            BinaryPrimitives.WriteInt32LittleEndian(header, Magic);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), Version);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), KindImage);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), image.Width);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), image.Height);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(20), json.Length);
            await _pipe.WriteAsync(header);
            await _pipe.WriteAsync(json);
            await _pipe.WriteAsync(image.Data);
            await _pipe.FlushAsync();
        }

        public void Cancel()
        {
            try
            {
                if (_connected.IsCompletedSuccessfully)
                {
                    var header = new byte[24];
                    BinaryPrimitives.WriteInt32LittleEndian(header, Magic);
                    BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), Version);
                    BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), KindCancel);
                    _pipe.Write(header);
                }
            }
            catch (IOException)
            {
                // El editor ya se ha ido: nada que cancelar.
            }
            Dispose();
        }

        public void Dispose() => _pipe.Dispose();
    }

    /// <summary>Lado del editor. Devuelve null si el residente cancela o desaparece.</summary>
    public static async Task<(PixelBuffer Image, CaptureInfo Info)?> ReceiveAsync(string pipeName, TimeSpan timeout)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.In, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var cts = new CancellationTokenSource(timeout);
            await pipe.ConnectAsync(s_connectTimeout, cts.Token);

            var header = new byte[24];
            await pipe.ReadExactlyAsync(header.AsMemory(0, 12), cts.Token);
            if (BinaryPrimitives.ReadInt32LittleEndian(header) != Magic) return null;
            if (BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8)) != KindImage) return null;
            await pipe.ReadExactlyAsync(header.AsMemory(12, 12), cts.Token);

            int width = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(12));
            int height = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(16));
            int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(20));
            var json = new byte[jsonLength];
            await pipe.ReadExactlyAsync(json, cts.Token);
            var info = JsonSerializer.Deserialize(json, CaptureInfoJsonContext.Default.CaptureInfo)!;
            var pixels = new byte[checked(width * height * 4)];
            await pipe.ReadExactlyAsync(pixels, cts.Token);
            return (new PixelBuffer(width, height, pixels) { SourceDpi = info.SourceDpi }, info);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or EndOfStreamException or TimeoutException)
        {
            Log.Info($"Canal de imagen cerrado sin imagen: {ex.GetType().Name}");
            return null;
        }
    }
}

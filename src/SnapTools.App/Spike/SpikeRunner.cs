using SnapTools.Core.Imaging;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using System.Text;
using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Editor;
using SnapTools.Interop;
using SnapTools.Overlay;
using SnapTools.Services.Export;

namespace SnapTools.App.Spike;

/// <summary>
/// Mediciones de rendimiento. Uso: SnapTools.exe --spike [--out informe.md]
/// Muestra el overlay varias veces durante ~0,3 s y abre/cierra una ventana del editor.
/// </summary>
internal static class SpikeRunner
{
    public static async Task RunAsync(string[] args)
    {
        string outPath = GetArg(args, "--out") ?? Path.Combine(Services.Storage.AppPaths.LocalDirectory, "spike-results.md");
        var report = new StringBuilder();
        report.AppendLine($"# Resultados del spike — {DateTime.Now:yyyy-MM-dd HH:mm}");
        report.AppendLine();
        report.AppendLine($"- Proceso hasta WinUI listo: {PerfTimer.FromTimestamp(Program.StartTimestamp).ElapsedMs:F0} ms");
        report.AppendLine($"- Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, AOT: {!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");

        var monitors = Monitors.GetAll();
        report.AppendLine($"- Monitores: {string.Join("; ", monitors.Select(m => $"{m.Bounds} @ {m.Dpi} dpi{(m.IsPrimary ? " (principal)" : "")}"))}");
        report.AppendLine();

        // --- Memoria en reposo (WinUI inicializado, sin ventanas) ---
        Log.Debug("Spike: Memoria en reposo (WinUI inicializado, sin ventanas)");
        await Task.Delay(3000);
        GC.Collect();
        var memIdle = ProcessMemory.GetCurrent();
        report.AppendLine("## Memoria");
        report.AppendLine($"- Reposo (WinUI iniciado, sin ventanas): privada {memIdle.PrivateMb:F1} MB, working set {memIdle.WorkingSetMb:F1} MB");
        ProcessMemory.TrimWorkingSet();
        await Task.Delay(500);
        var memTrim = ProcessMemory.GetCurrent();
        report.AppendLine($"- Reposo tras recortar working set: privada {memTrim.PrivateMb:F1} MB, working set {memTrim.WorkingSetMb:F1} MB");

        // --- Captura de todos los monitores ---
        Log.Debug("Spike: Captura de todos los monitores");
        report.AppendLine();
        report.AppendLine("## Captura de todos los monitores (BitBlt)");
        foreach (bool captureBlt in new[] { false, true })
        {
            var times = new List<double>();
            for (int i = 0; i < 20; i++)
            {
                var t = PerfTimer.Start();
                using var snap = ScreenCapturer.CaptureAll(captureBlt, includeWindows: false);
                times.Add(t.ElapsedMs);
            }
            report.AppendLine($"- CAPTUREBLT={captureBlt}: {Stats(times)}");
        }
        {
            var times = new List<double>();
            int count = 0;
            for (int i = 0; i < 20; i++)
            {
                var t = PerfTimer.Start();
                count = WindowEnumerator.Snapshot().Count;
                times.Add(t.ElapsedMs);
            }
            report.AppendLine($"- Enumeración de ventanas ({count} ventanas): {Stats(times)}");
        }

        // --- Captura de ventana + PNG (objetivo: < 200 ms) ---
        Log.Debug("Spike: Captura de ventana + PNG (objetivo: < 200 ms)");
        report.AppendLine();
        report.AppendLine("## Captura de ventana → PNG (PrintWindow + WIC)");
        var target = WindowEnumerator.Snapshot().FirstOrDefault(w => !string.IsNullOrEmpty(w.Title));
        if (target is not null)
        {
            var times = new List<double>();
            var pngPath = Path.Combine(Path.GetDirectoryName(outPath)!, "spike-window.png");
            for (int i = 0; i < 10; i++)
            {
                var t = PerfTimer.Start();
                var img = WindowCapturer.CaptureWithPrintWindow(target.Handle);
                await ImageEncoder.SaveAsync(img, pngPath, ExportFormat.Png);
                times.Add(t.ElapsedMs);
            }
            report.AppendLine($"- Ventana de {target.Bounds.Width}×{target.Bounds.Height}: {Stats(times)}");
        }

        // --- Overlay: tiempo hasta el primer frame ---
        Log.Debug("Spike: Overlay: tiempo hasta el primer frame");
        report.AppendLine();
        report.AppendLine("## Atajo → overlay visible (captura + ventanas + primer frame)");
        {
            var times = new List<double>();
            using var overlay = new SelectionOverlay();
            for (int i = 0; i < 10; i++)
            {
                var tcs = new TaskCompletionSource<double>();
                void Handler(double ms) => tcs.TrySetResult(ms);
                overlay.FirstFrameShown += Handler;
                var t = PerfTimer.Start();
                var snap = ScreenCapturer.CaptureAll();
                overlay.Show(snap, new OverlayOptions(), t);
                times.Add(await tcs.Task);
                overlay.FirstFrameShown -= Handler;
                await Task.Delay(250);
                overlay.Close();
                snap.Dispose();
                await Task.Delay(150);
            }
            report.AppendLine($"- {Stats(times)}");
        }

        // --- Editor WinUI + Win2D ---
        Log.Debug("Spike: Editor WinUI + Win2D");
        report.AppendLine();
        report.AppendLine("## Apertura del editor (ventana WinUI 3 + lienzo Win2D)");
        for (int i = 0; i < 2; i++)
        {
            using var snap = ScreenCapturer.CaptureAll(includeWindows: false);
            var img = snap.Extract(snap.Monitors[0].Monitor.Bounds);
            var tcs = new TaskCompletionSource<double>();
            var t = PerfTimer.Start();
            var window = new EditorWindow(new EditorDocument(img, new CaptureInfo(DateTime.Now, CaptureKind.Screen, null, null)), new SpikeEditorHost());
            window.FirstDraw += () => tcs.TrySetResult(t.ElapsedMs);
            window.Activate();
            var ms = await tcs.Task;
            report.AppendLine($"- {(i == 0 ? "En frío" : "En caliente")}: {ms:F1} ms");
            await Task.Delay(1000);
            if (i == 0)
            {
                var memOpen = ProcessMemory.GetCurrent();
                report.AppendLine($"- Memoria con el editor abierto: privada {memOpen.PrivateMb:F1} MB, working set {memOpen.WorkingSetMb:F1} MB");
            }
            window.Close();
            await Task.Delay(500);
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        ProcessMemory.TrimWorkingSet();
        await Task.Delay(2000);
        var memAfter = ProcessMemory.GetCurrent();
        report.AppendLine($"- Memoria tras cerrar el editor y recortar: privada {memAfter.PrivateMb:F1} MB, working set {memAfter.WorkingSetMb:F1} MB");

        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        await File.WriteAllTextAsync(outPath, report.ToString());
        Log.Info($"Spike completado: {outPath}");
    }

    private static string Stats(List<double> values)
    {
        var sorted = values.Order().ToList();
        double p50 = sorted[sorted.Count / 2];
        double p95 = sorted[(int)Math.Ceiling(sorted.Count * 0.95) - 1];
        return $"mediana {p50:F1} ms · p95 {p95:F1} ms · mín {sorted[0]:F1} · máx {sorted[^1]:F1} (n={values.Count})";
    }

    private static string? GetArg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}

/// <summary>Anfitrión mínimo para medir la apertura del editor en el spike.</summary>
internal sealed class SpikeEditorHost : IEditorHost
{
    public AppSettings Settings { get; } = new();
    public void SaveSettings(Action<AppSettings> change) { }
    public UnsavedChoice AskUnsaved(nint owner) => UnsavedChoice.Discard;
    public void CloseRefused(nint window) { }
    public void NewCapture(nint owner) { }
    public bool CopyImage(PixelBuffer image) => true;
    public Task<string> QuickSaveAsync(PixelBuffer image, CaptureInfo info) => Task.FromResult("");
    public Task<string?> SaveAsAsync(nint owner, SnapTools.Core.Document.EditorDocument document, Func<PixelBuffer> render) => Task.FromResult<string?>(null);
    public void OpenFileDialog(nint owner) { }
    public void Pin(PixelBuffer image) { }
    public Task<string> ExtractTextAsync(PixelBuffer image) => Task.FromResult("");
    public void SaveRecovery(SnapTools.Core.Document.EditorDocument document) { }
    public void ClearRecovery() { }
    public Task<string> CreateDragFileAsync(PixelBuffer image, CaptureInfo info) => Task.FromResult("");
    public void ShowInFolder(string path) { }
    public void OpenWith(nint owner, string path) { }
}

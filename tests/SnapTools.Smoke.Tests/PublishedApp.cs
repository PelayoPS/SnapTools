using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Shouldly;

namespace SnapTools.Smoke.Tests;

/// <summary>
/// La app publicada, abierta en un escritorio de Windows aparte: no aparece en pantalla ni roba el foco a
/// quien esté usando el equipo. Trabaja sobre una copia en modo portable, así que tampoco toca sus datos.
/// </summary>
public sealed class PublishedApp : IDisposable
{
    private const string DesktopName = "SnapTools.Smoke";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20); // un runner de CI es lento en el primer arranque

    private readonly string? _source = Environment.GetEnvironmentVariable("SNAPTOOLS_EXE");
    private readonly List<Process> _started = [];
    private string? _folder;

    public string Folder => _folder ??= Copy();

    public string LogFile => Path.Combine(Folder, "Data", "logs", "snaptools.log");

    private string SettingsFile => Path.Combine(Folder, "Data", "settings.json");

    /// <summary>Ejecuta la prueba en un hilo del escritorio aparte y cierra al final todo lo que haya abierto.</summary>
    public void Run(Action test)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(_source), "Define SNAPTOOLS_EXE con la ruta del SnapTools.exe publicado.");
        Assert.SkipWhen(Process.GetProcessesByName("SnapTools").Length > 0, "Hay un SnapTools abierto: recibiría él las órdenes de la prueba.");

        var data = Path.Combine(Folder, "Data");
        if (Directory.Exists(data)) Directory.Delete(data, recursive: true);

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var desktop = Native.CreateDesktopW(DesktopName, 0, 0, 0, Native.GENERIC_ALL, 0);
            try
            {
                if (desktop == 0 || !Native.SetThreadDesktop(desktop)) throw new Win32Exception();
                test();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                // También los que haya arrancado la propia app: el editor prepara un residente si no lo hay.
                foreach (var process in Process.GetProcessesByName("SnapTools").Where(IsOurs).Concat(_started))
                {
                    if (!process.HasExited) process.Kill();
                    process.WaitForExit();
                    process.Dispose();
                }
                _started.Clear();
                Native.CloseDesktop(desktop);
            }
        });
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }

    private bool IsOurs(Process process)
    {
        try { return process.MainModule?.FileName.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) == true; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return false; } // ya se ha cerrado
    }

    public unsafe Process Launch(string arguments)
    {
        var command = $"\"{Path.Combine(Folder, "SnapTools.exe")}\" {arguments}\0".ToCharArray();
        fixed (char* desktop = DesktopName)
        fixed (char* line = command)
        {
            var startup = new Native.STARTUPINFO { cb = sizeof(Native.STARTUPINFO), lpDesktop = desktop };
            if (!Native.CreateProcessW(null, line, 0, 0, false, 0, 0, Folder, startup, out var info)) throw new Win32Exception();
            var process = Process.GetProcessById(info.processId);
            _ = process.Handle; // así se puede leer ExitCode aunque no lo haya creado la clase Process
            Native.CloseHandle(info.thread);
            Native.CloseHandle(info.process);
            _started.Add(process);
            return process;
        }
    }

    /// <summary>Arranca el proceso residente, como al iniciar sesión en Windows.</summary>
    public Process LaunchResident()
    {
        var resident = Launch("--autostart");
        WaitUntil("el proceso residente", () => ReadLog().Contains("residente iniciado", StringComparison.Ordinal));
        return resident;
    }

    /// <summary>Abre la app y espera a que su ventana tenga contenido.</summary>
    public (Process Process, AutomationElement Window) Open(string arguments)
    {
        var process = Launch(arguments);
        var window = WaitFor($"la ventana de {arguments}", () =>
        {
            if (process.HasExited) throw new InvalidOperationException($"SnapTools {arguments} terminó con el código 0x{process.ExitCode:X8}. Registro:\n{ReadLog()}");
            var hwnd = Native.FindVisibleWindow(process.Id);
            return hwnd == 0 ? null : AutomationElement.FromHandle(hwnd);
        });
        WaitFor("los controles", () => Focusable(window).Count > 0 ? window : null);
        return (process, window);
    }

    public void Close(Process process, AutomationElement window)
    {
        ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close();
        process.WaitForExit(s_timeout).ShouldBeTrue("la ventana se cierra y el proceso termina");
        process.ExitCode.ShouldBe(0);
    }

    /// <summary>Cierra el residente con la orden de salir.</summary>
    public void Exit(Process resident)
    {
        Launch("--exit");
        resident.WaitForExit(10000).ShouldBeTrue("--exit cierra el proceso residente");
    }

    public void WriteSettings(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, json);
    }

    /// <summary>La configuración guardada, o "" si la app la está sustituyendo en ese momento.</summary>
    public string ReadSettings()
    {
        try
        {
            return ReadShared(SettingsFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    public string ReadLog() => File.Exists(LogFile) ? ReadShared(LogFile) : "(sin registro)";

    /// <summary>Lee un archivo sin impedir que la app lo escriba o lo sustituya.</summary>
    private static string ReadShared(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    public void ShouldHaveNoErrors() => ReadLog().Split('\n').Where(l => l.Contains("[Error]", StringComparison.Ordinal)).ShouldBeEmpty();

    /// <summary>Controles a los que se llega con el teclado.</summary>
    public static List<AutomationElement> Focusable(AutomationElement window) =>
        window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsKeyboardFocusableProperty, true)).Cast<AutomationElement>().ToList();

    /// <summary>Primer control cuyo nombre empieza por ese texto (los botones llevan detrás su atajo).</summary>
    public static AutomationElement? Named(AutomationElement window, string name)
    {
        foreach (AutomationElement element in window.FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            try
            {
                if (element.Current.Name.StartsWith(name, StringComparison.Ordinal)) return element;
            }
            catch (ElementNotAvailableException)
            {
                // La barra se rehace al cambiar la selección: ese control ya no está.
            }
        }
        return null;
    }

    /// <summary>Espera a que esté ese botón y lo pulsa.</summary>
    public static void Click(AutomationElement window, string name)
    {
        var button = WaitFor($"el botón {name}", () => Named(window, name));
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    /// <summary>Espera a que se abra el overlay de captura y devuelve su ventana.</summary>
    public static nint WaitForOverlay()
    {
        nint overlay = 0;
        WaitUntil("el overlay", () => (overlay = Native.FindWindowW("SnapTools.Overlay", null)) != 0);
        return overlay;
    }

    public static void WaitUntil(string what, Func<bool> condition) => WaitFor(what, () => condition() ? what : null);

    public static T WaitFor<T>(string what, Func<T?> probe) where T : class
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (probe() is { } found) return found;
            if (clock.Elapsed > s_timeout) throw new TimeoutException($"No ha aparecido {what} en {s_timeout.TotalSeconds:F0} s.");
            Thread.Sleep(50);
        }
    }

    private string Copy()
    {
        var source = Path.GetDirectoryName(Path.GetFullPath(_source!))!;
        var target = Path.Combine(Path.GetTempPath(), "snaptools-humo-" + Guid.NewGuid().ToString("N"));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.StartsWith("Data", StringComparison.Ordinal) || Path.GetExtension(file) == ".pdb") continue;
            var copy = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        File.WriteAllText(Path.Combine(target, "portable.flag"), "");
        return target;
    }

    public void Dispose()
    {
        if (_folder is not null) Directory.Delete(_folder, recursive: true);
    }
}

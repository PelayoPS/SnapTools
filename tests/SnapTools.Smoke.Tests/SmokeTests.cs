using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shouldly;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;

namespace SnapTools.Smoke.Tests;

/// <summary>Lo que solo se ve en la app publicada: que arranca, que se cierra, que es accesible y que cumple lo prometido.</summary>
public sealed class SmokeTests(PublishedApp app) : IClassFixture<PublishedApp>
{
    [Fact]
    public void Published_folder_is_complete() => app.Run(() =>
    {
        // Sin SnapTools.pri la app arranca, pero sin los estilos de WinUI (dotnet publish se lo dejaba).
        foreach (var file in new[] { "SnapTools.pri", "libwebp.dll", "THIRD-PARTY-NOTICES.md" })
        {
            File.Exists(Path.Combine(app.Folder, file)).ShouldBeTrue(file);
        }
    });

    /// <summary>A todo lo que se llega con el teclado hay que poder ponerle nombre un lector de pantalla.</summary>
    [Theory]
    [InlineData("--main", 5)]
    [InlineData("--welcome", 4)]
    [InlineData("--settings", 30)]
    [InlineData("--history", 2)]
    [InlineData("--open {imagen}", 25)]
    public void Window_opens_with_every_control_named_and_closes(string arguments, int minimumControls) => app.Run(() =>
    {
        var (process, window) = app.Open(arguments.Replace("{imagen}", $"\"{SampleImage()}\"", StringComparison.Ordinal));
        PublishedApp.WaitFor("todos los controles", () => PublishedApp.Focusable(window).Count >= minimumControls ? window : null);

        PublishedApp.Focusable(window)
            .Where(e => string.IsNullOrWhiteSpace(e.Current.Name))
            .Select(e => $"{e.Current.ControlType.ProgrammaticName} en {e.Current.BoundingRectangle}")
            .ShouldBeEmpty();
        Native.CountSockets(process.Id).ShouldBe(0);

        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Solo con el teclado: elegir un objeto, borrarlo, deshacer y guardar.</summary>
    [Fact]
    public void Editor_works_with_the_keyboard_alone() => app.Run(() =>
    {
        const int Tab = 0x09, Delete = 0x2E;
        app.WriteSettings("""{ "language": "en" }""");
        var (process, window) = app.Open($"--open \"{SampleProject()}\"");
        bool Enabled(string name) => PublishedApp.Named(window, name) is { } control && control.Current.IsEnabled;
        void Press(int key, bool ctrl = false) => Native.PressKey(window.Current.NativeWindowHandle, key, ctrl);

        Press('V');
        Press(Tab);
        PublishedApp.WaitUntil("el botón de eliminar", () => Enabled("Delete"));
        Enabled("Undo").ShouldBeFalse();

        Press(Delete);
        PublishedApp.WaitUntil("que se pueda deshacer", () => Enabled("Undo"));
        PublishedApp.WaitUntil("que la barra se vacíe", () => PublishedApp.Named(window, "Delete") is null);

        Press('Z', ctrl: true);
        PublishedApp.WaitUntil("que se pueda rehacer", () => Enabled("Redo"));
        Enabled("Undo").ShouldBeFalse();

        Press('S', ctrl: true);
        var folder = Path.Combine(app.Folder, "Captures");
        var saved = PublishedApp.WaitFor("la imagen guardada", () => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.png").FirstOrDefault() : null);
        PublishedApp.WaitUntil("el aviso de guardado", () => PublishedApp.Named(window, "Saved") is not null);
        app.Close(process, window);

        var image = new PngBitmapDecoder(new Uri(saved), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        (image.PixelWidth, image.PixelHeight).ShouldBe((300, 200));
        Pixel(image, 150, 100).ShouldBe(Colors.Red); // el rectángulo borrado ha vuelto
        Pixel(image, 10, 10).ShouldBe(Colors.White);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Con cambios sin guardar pregunta; se puede seguir editando, guardar o descartarlos.</summary>
    /// <summary>Como el que podría enviar otra persona: con una ruta en lugar del nombre de la fuente.</summary>
    [Fact]
    public void A_project_with_a_path_as_font_opens_with_the_normal_one() => app.Run(() =>
    {
        var path = Path.Combine(app.Folder, "ajeno.snapt");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var json = new StreamWriter(zip.CreateEntry("document.json").Open()))
            {
                json.Write("""
                    {"version":1,"width":200,"height":100,"sourceDpi":96,"objects":[{"type":"text","id":1,"position":[10,10],"text":"Hola","size":[60,30],
                    "style":{"fontFamily":"C:\\no-existe\\a.ttf#Impact","fontSize":24,"color":"#FF0000"}}]}
                    """);
            }
            using var image = zip.CreateEntry("image.bgra").Open();
            image.Write(new byte[200 * 100 * 4]);
        }

        var (process, window) = app.Open($"--open \"{path}\"");
        PublishedApp.WaitUntil("la imagen en pantalla", () => app.ReadLog().Contains("imagen visible", StringComparison.Ordinal));
        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    [Fact]
    public void Closing_the_editor_with_unsaved_changes_asks_first() => app.Run(() =>
    {
        const int Discard = 2;
        app.WriteSettings("""{ "language": "en", "saveFolder": "Closing" }""");
        int Saved() => Directory.EnumerateFiles(Path.Combine(app.Folder, "Closing"), "*.png").Count();
        var (process, window) = OpenAndEdit();
        AskToClose(window);
        Native.CancelDialog(WaitForDialog());
        PublishedApp.WaitUntil("que se cierre el diálogo", () => Native.FindWindowW("#32770", "SnapTools") == 0);
        process.HasExited.ShouldBeFalse();

        AskToClose(window);
        Native.ChooseInDialog(WaitForDialog(), 0);
        process.WaitForExit(20000).ShouldBeTrue("guarda y se cierra");
        process.ExitCode.ShouldBe(0);
        Saved().ShouldBe(1);

        (process, window) = OpenAndEdit();
        AskToClose(window);
        Native.ChooseInDialog(WaitForDialog(), Discard);
        process.WaitForExit(20000).ShouldBeTrue("se cierra sin guardar");
        Saved().ShouldBe(1);
        app.ShouldHaveNoErrors();

        static void AskToClose(AutomationElement editor) => ((WindowPattern)editor.GetCurrentPattern(WindowPattern.Pattern)).Close();
    });

    /// <summary>Lo que hace el instalador antes de cambiar los archivos: cierra todo, pero nunca sin preguntar.</summary>
    [Fact]
    public void Closing_everything_respects_unsaved_changes() => app.Run(() =>
    {
        const int Discard = 2;
        app.WriteSettings("""{ "language": "en", "welcomeShown": true, "checkForUpdates": false }""");
        var resident = app.LaunchResident();
        var (settings, _) = app.Open("--settings");
        var (editor, _) = OpenAndEdit();

        var close = app.Launch("--close-all");
        Native.CancelDialog(WaitForDialog());
        close.WaitForExit(4000).ShouldBeTrue("al cancelar lo dice enseguida, sin agotar la espera");
        close.ExitCode.ShouldBe(1, "el usuario ha cancelado");
        settings.WaitForExit(20000).ShouldBeTrue("se cierra, aunque la orden no la espera si se cancela");
        editor.HasExited.ShouldBeFalse();
        resident.HasExited.ShouldBeFalse("si no se actualiza, SnapTools sigue en marcha");

        close = app.Launch("--close-all");
        Native.ChooseInDialog(WaitForDialog(), Discard);
        close.WaitForExit(20000).ShouldBeTrue();
        close.ExitCode.ShouldBe(0);
        editor.HasExited.ShouldBeTrue();
        resident.HasExited.ShouldBeTrue();

        close = app.Launch("--close-all");
        close.WaitForExit(20000).ShouldBeTrue();
        close.ExitCode.ShouldBe(0, "no había nada abierto");
        app.ShouldHaveNoErrors();
    });

    /// <summary>Lo que no se puede abrir explica por qué, en lugar de cerrarse sin más.</summary>
    [Theory]
    [InlineData(true, "the image is too large (20000000 × 1 px).")]
    [InlineData(false, "the project file is damaged.")]
    public void A_file_that_cannot_be_opened_says_why(bool tooLarge, string reason) => app.Run(() =>
    {
        // Demasiado grande para cualquier equipo: sin tarjeta gráfica, como en la CI, el límite es de millones de píxeles.
        var path = tooLarge
            ? SaveProject("enorme", new PixelBuffer(20_000_000, 1))
            : SaveProject("roto", new PixelBuffer(300, 200), new StrokeObject(1, [], new StrokeStyle(ArgbColor.Red, 4), Highlighter: false)); // un trazo sin puntos
        app.WriteSettings("""{ "language": "en" }""");

        var process = app.Launch($"--open \"{path}\"");
        var message = AutomationElement.FromHandle(WaitForDialog());
        PublishedApp.WaitFor("la explicación", () => PublishedApp.Named(message, "Could not open the file: " + reason));
        app.Close(process, message);
    });

    /// <summary>El editor se quita de en medio para capturar y vuelve si se cancela.</summary>
    [Fact]
    public void New_capture_from_the_editor_can_be_cancelled() => app.Run(() =>
    {
        const int Escape = 0x1B;
        var (process, window) = app.Open($"--open \"{SampleImage()}\"");
        nint editor = window.Current.NativeWindowHandle;

        // La primera vez no hay residente y lo arranca el editor; la segunda ya está en marcha.
        for (int i = 0; i < 2; i++)
        {
            Native.PressKey(editor, 'N', ctrl: true);
            var overlay = PublishedApp.WaitForOverlay();
            Native.IsIconic(editor).ShouldBeTrue("si no, taparía lo que se quiere capturar");
            Native.PostKey(overlay, Escape);
            PublishedApp.WaitUntil("que vuelva el editor", () => !Native.IsIconic(editor));
            Native.FindWindowW("SnapTools.Overlay", null).ShouldBe(0);
        }

        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Al abrir la app sale su ventana, una sola; se aparta para capturar y vuelve si se cancela.</summary>
    [Fact]
    public void Opening_the_app_shows_its_main_window() => app.Run(() =>
    {
        const int Escape = 0x1B;
        const string WindowClass = "WinUIDesktopWin32WindowClass";
        app.WriteSettings("""{ "language": "en", "welcomeShown": true }""");
        app.Launch("");
        nint main = 0;
        PublishedApp.WaitUntil("la ventana principal", () => (main = Native.FindWindowW(WindowClass, "SnapTools")) != 0);

        var second = app.Launch("");
        second.WaitForExit(10000).ShouldBeTrue("solo avisa al que ya está en marcha");
        second.ExitCode.ShouldBe(0);

        NewCapture(main);
        var overlay = PublishedApp.WaitForOverlay();
        Native.IsIconic(main).ShouldBeTrue("si no, saldría en la captura");
        Native.PostKey(overlay, Escape);
        PublishedApp.WaitUntil("que vuelva la ventana", () => !Native.IsIconic(main));

        NewCapture(main);
        Native.PostKey(PublishedApp.WaitForOverlay(), '3'); // el monitor completo
        PublishedApp.WaitUntil("que el editor ocupe su lugar", () =>
            Native.FindWindowW(WindowClass, "SnapTools") == 0 && Native.FindWindowW(WindowClass, null) != 0);
        app.ShouldHaveNoErrors();
    });

    /// <summary>El tipo y el retardo elegidos en la ventana principal: monitor completo, sin pasar por el overlay.</summary>
    [Fact]
    public void Main_window_captures_what_was_chosen_after_the_delay() => app.Run(() =>
    {
        app.WriteSettings("""{ "language": "en", "welcomeShown": true, "mainCaptureKind": "Screen", "mainDelaySeconds": 1 }""");
        app.LaunchResident();
        var (process, window) = app.Open("--main");
        NewCapture(window.Current.NativeWindowHandle);
        PublishedApp.WaitUntil("la cuenta atrás", () => Native.FindWindowW("SnapTools.Countdown", null) != 0);
        process.WaitForExit(20000).ShouldBeTrue("con la captura hecha, la ventana se cierra");
        Native.FindWindowW("SnapTools.Overlay", null).ShouldBe(0);
        Native.FindWindowW("SnapTools.Toast", null).ShouldBe(0); // la ha cerrado la app, no el usuario
        PublishedApp.WaitUntil("el editor", () => Native.FindWindowW("WinUIDesktopWin32WindowClass", null) != 0);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Cerrar la ventana deja la app en la bandeja y lo dice una vez, o la cierra si así se ha elegido.</summary>
    [Fact]
    public void Closing_the_main_window_keeps_the_app_in_the_tray_or_exits() => app.Run(() =>
    {
        app.WriteSettings("""{ "language": "en", "welcomeShown": true }""");
        var resident = app.LaunchResident();
        CloseMainWindow();
        PublishedApp.WaitUntil("el aviso", () => Native.FindWindowW("SnapTools.Toast", null) != 0);
        resident.HasExited.ShouldBeFalse();
        app.Exit(resident);

        // Con el aviso ya visto no se repite.
        resident = app.LaunchResident();
        CloseMainWindow();
        Thread.Sleep(700);
        Native.FindWindowW("SnapTools.Toast", null).ShouldBe(0);
        resident.HasExited.ShouldBeFalse();
        app.Exit(resident);

        app.WriteSettings("""{ "language": "en", "welcomeShown": true, "keepInTray": false }""");
        resident = app.LaunchResident();
        CloseMainWindow();
        resident.WaitForExit(10000).ShouldBeTrue("con la opción quitada, cerrar la ventana cierra la app");

        // Tras cancelar una captura, cerrarla minimizada (desde la barra de tareas) sigue siendo cosa del usuario.
        resident = app.LaunchResident();
        var (main, mainWindow) = app.Open("--main");
        nint handle = mainWindow.Current.NativeWindowHandle;
        NewCapture(handle);
        Native.PostKey(PublishedApp.WaitForOverlay(), 0x1B);
        PublishedApp.WaitUntil("que vuelva la ventana", () => !Native.IsIconic(handle));
        Thread.Sleep(300);
        var pattern = (WindowPattern)mainWindow.GetCurrentPattern(WindowPattern.Pattern);
        pattern.SetWindowVisualState(WindowVisualState.Minimized);
        PublishedApp.WaitUntil("que se minimice", () => Native.IsIconic(handle));
        app.Close(main, mainWindow);
        resident.WaitForExit(10000).ShouldBeTrue("también minimizada");
        app.ShouldHaveNoErrors();

        void CloseMainWindow()
        {
            var (process, window) = app.Open("--main");
            app.Close(process, window);
        }
    });

    private static void NewCapture(nint window)
    {
        PublishedApp.Click(AutomationElement.FromHandle(window), "New capture");
    }

    /// <summary>Avisa una vez de la versión nueva, se puede desactivar y el residente nunca se conecta.</summary>
    [Fact]
    public void New_versions_are_announced_once_unless_disabled() => app.Run(() =>
    {
        using var feed = new ReleaseServer("""[{ "tag_name": "v98.0.0", "draft": false }, { "tag_name": "v99.0.0-alpha.1", "draft": false }, { "tag_name": "v99.9.9", "draft": true }]""");
        // Las de prueba solo se ofrecen a quien ya usa una: depende de con qué versión se haya compilado la app.
        bool prerelease = FileVersionInfo.GetVersionInfo(Path.Combine(app.Folder, "SnapTools.exe")).ProductVersion!.Split('+')[0].Contains('-');
        string offered = prerelease ? "99.0.0-alpha.1" : "98.0.0";
        app.WriteSettings("""{ "language": "en", "welcomeShown": true, "checkForUpdates": false }""");
        var resident = app.LaunchResident();
        Thread.Sleep(2500);
        feed.Requests.ShouldBeEmpty("está desactivado");
        app.Exit(resident);

        app.WriteSettings("""{ "language": "en", "welcomeShown": true }""");
        resident = app.LaunchResident();
        // Con su título, que se pone después de crear la ventana.
        PublishedApp.WaitUntil($"el aviso de la {offered}", () => Native.FindWindowW("SnapTools.Toast", $"SnapTools {offered} is available") != 0);
        Native.CountSockets(resident.Id).ShouldBe(0);
        feed.Requests.ShouldBe(["SnapTools"], "una consulta, sin más identificación que el nombre de la app");
        app.Exit(resident);

        // Ya se ha consultado hoy.
        resident = app.LaunchResident();
        Thread.Sleep(2500);
        feed.Requests.Count.ShouldBe(1);
        Native.FindWindowW("SnapTools.Toast", null).ShouldBe(0);
        app.Exit(resident);

        // Al día siguiente se vuelve a consultar, pero de esa versión ya se avisó.
        app.WriteSettings($$"""{ "language": "en", "welcomeShown": true, "lastUpdateCheck": "{{DateTime.UtcNow.AddDays(-1):O}}", "availableUpdate": "{{offered}}" }""");
        resident = app.LaunchResident();
        PublishedApp.WaitUntil("la consulta", () => feed.Requests.Count == 2);
        Thread.Sleep(1500);
        Native.FindWindowW("SnapTools.Toast", null).ShouldBe(0);
        app.Exit(resident);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Si la consulta falla, abrir SnapTools otra vez no la repite: se espera una hora.</summary>
    [Fact]
    public void Failed_update_check_is_not_repeated_on_every_start() => app.Run(() =>
    {
        using var feed = new ReleaseServer("""{ "message": "Not Found" }""");
        app.WriteSettings("""{ "language": "en", "welcomeShown": true }""");
        var resident = app.LaunchResident();
        PublishedApp.WaitUntil("el fallo anotado", () => app.ReadSettings().Contains("\"lastUpdateFailure\": \"", StringComparison.Ordinal));
        app.Exit(resident);

        resident = app.LaunchResident();
        Thread.Sleep(2500);
        feed.Requests.Count.ShouldBe(1);
        app.Exit(resident);
        app.ShouldHaveNoErrors();
    });

    [Theory]
    [InlineData("""[{ "tag_name": "v99.0.0", "draft": false }]""", "SnapTools 99.0.0 is available")]
    [InlineData("""[{ "tag_name": "v0.1.0", "draft": false }]""", "You have the latest version.")]
    [InlineData("""{ "message": "Not Found" }""", "Could not check. Try again later.")]
    public void Settings_look_for_new_versions_on_demand(string response, string expected) => app.Run(() =>
    {
        using var feed = new ReleaseServer(response);
        app.WriteSettings("""{ "language": "en", "welcomeShown": true, "checkForUpdates": false }""");
        var (process, window) = app.Open("--settings");
        PublishedApp.Click(window, "Look for updates now");
        PublishedApp.WaitFor(expected, () => PublishedApp.Named(window, expected));
        Native.CountSockets(process.Id).ShouldBe(0);
        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Menos de 40 MB en reposo y ninguna conexión de red.</summary>
    [Fact]
    public void Resident_is_light_offline_and_exits_on_command() => app.Run(() =>
    {
        var resident = app.LaunchResident();
        Thread.Sleep(4000); // deja pasar las tareas de limpieza del arranque

        resident.Refresh();
        resident.HasExited.ShouldBeFalse();
        (resident.PrivateMemorySize64 / (1024 * 1024)).ShouldBeLessThan(40);
        Native.CountSockets(resident.Id).ShouldBe(0);

        app.Exit(resident);
        resident.ExitCode.ShouldBe(0);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Que la comprobación de "sin red" detecta de verdad una conexión.</summary>
    [Fact]
    public void Socket_counter_sees_open_sockets()
    {
        int before = Native.CountSockets(Environment.ProcessId);
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, 0));
        Native.CountSockets(Environment.ProcessId).ShouldBe(before + 2);
    }

    /// <summary>Abre un proyecto en el editor y borra su único objeto: queda con un cambio sin guardar.</summary>
    private (System.Diagnostics.Process, AutomationElement) OpenAndEdit()
    {
        const int Tab = 0x09, Delete = 0x2E;
        var opened = app.Open($"--open \"{SampleProject()}\"");
        nint hwnd = opened.Window.Current.NativeWindowHandle;
        Native.PressKey(hwnd, 'V');
        Native.PressKey(hwnd, Tab);
        PublishedApp.WaitUntil("el botón de eliminar", () => PublishedApp.Named(opened.Window, "Delete") is not null);
        Native.PressKey(hwnd, Delete);
        PublishedApp.WaitUntil("que se pueda deshacer", () => PublishedApp.Named(opened.Window, "Undo") is { } undo && undo.Current.IsEnabled);
        return opened;
    }

    /// <summary>Mover con las flechas un objeto y después otro son dos pasos: deshacer solo devuelve el segundo.</summary>
    [Fact]
    public void Moving_another_object_is_another_undo_step() => app.Run(() =>
    {
        const int Tab = 0x09, Right = 0x27;
        app.WriteSettings("""{ "language": "en" }""");
        ShapeObject Box(int id, float x) => new(id, ShapeKind.Rectangle, new RectF(x, 50, 50, 50), new StrokeStyle(ArgbColor.Red, 4), FillMode.Both, ArgbColor.Red);
        var (process, window) = app.Open($"--open \"{SaveProject("dos", new PixelBuffer(300, 200), Box(1, 50), Box(2, 150))}\"");
        bool Enabled(string name) => PublishedApp.Named(window, name) is { } control && control.Current.IsEnabled;
        void Press(int key, bool ctrl = false) => Native.PressKey(window.Current.NativeWindowHandle, key, ctrl);

        Press('V');
        foreach (int key in new[] { Tab, Right, Right, Tab, Right }) Press(key);
        PublishedApp.WaitUntil("que se pueda deshacer", () => Enabled("Undo"));

        Press('Z', ctrl: true);
        PublishedApp.WaitUntil("que se pueda rehacer", () => Enabled("Redo"));
        Enabled("Undo").ShouldBeTrue("queda por deshacer lo que se movió el primero");

        Press('Z', ctrl: true); // las dos flechas del primero son un solo paso
        PublishedApp.WaitUntil("que no quede nada por deshacer", () => !Enabled("Undo"));
        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Si el editor se cierra de golpe, queda una copia con los últimos cambios, también los de la segunda vez que se guarda.</summary>
    [Fact]
    public void Recovery_copy_has_the_latest_changes() => app.Run(() =>
    {
        app.WriteSettings("""{ "language": "en" }""");
        var (process, window) = OpenAndEdit();
        var path = Path.Combine(app.Folder, "Data", "recovery", $"editor-{process.Id}{ProjectFile.Extension}");
        PublishedApp.WaitUntil("la primera copia", () => File.Exists(path));
        var (image, first) = (ImageTime(), File.GetLastWriteTimeUtc(path));
        ProjectFile.Load(path).State.Objects.ShouldBeEmpty();

        Native.PressKey(window.Current.NativeWindowHandle, 'Z', ctrl: true);
        PublishedApp.WaitUntil("la segunda copia", () => File.GetLastWriteTimeUtc(path) > first);
        process.Kill();
        process.WaitForExit();

        var recovered = ProjectFile.Load(path);
        recovered.State.Objects.Count.ShouldBe(1, "deshacer ha devuelto el rectángulo");
        recovered.BaseImage.Data.ShouldAllBe(b => b == 255);
        ImageTime().ShouldBe(image, "la imagen no se vuelve a comprimir");
        app.ShouldHaveNoErrors();

        DateTimeOffset ImageTime()
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(path);
            return zip.GetEntry("image.bgra")!.LastWriteTime;
        }
    });

    /// <summary>Lo recuperado no está guardado en ningún sitio: cerrarlo pregunta, y si vuelve a fallar se vuelve a ofrecer.</summary>
    [Fact]
    public void Closing_a_recovered_edit_asks_first() => app.Run(() =>
    {
        const int Discard = 2;
        app.WriteSettings("""{ "language": "en" }""");
        var recovery = Path.Combine(app.Folder, "Data", "recovery");
        var (crashed, _) = OpenAndEdit();
        string CopyOf(int editor) => Path.Combine(recovery, $"editor-{editor}{ProjectFile.Extension}");
        var copy = CopyOf(crashed.Id);
        PublishedApp.WaitUntil("la copia", () => File.Exists(copy));
        crashed.Kill();
        crashed.WaitForExit();
        var claimed = Path.Combine(Directory.CreateDirectory(Path.Combine(recovery, "claimed")).FullName, "recovered" + ProjectFile.Extension);
        File.Move(copy, claimed);

        var (process, window) = app.Open($"--open \"{claimed}\"");
        PublishedApp.WaitUntil("otra copia sin tocar nada", () => File.Exists(CopyOf(process.Id)));
        ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close();
        Native.ChooseInDialog(WaitForDialog(), Discard);
        process.WaitForExit(20000).ShouldBeTrue("se cierra sin guardar");
        File.Exists(CopyOf(process.Id)).ShouldBeFalse();
        app.ShouldHaveNoErrors();
    });

    [Fact]
    public void Double_click_in_the_history_opens_one_editor() => app.Run(() =>
    {
        const string Id = "20261226-120000-000-abcd";
        app.WriteSettings("""{ "language": "en" }""");
        var history = Directory.CreateDirectory(Path.Combine(app.Folder, "Data", "history")).FullName;
        File.Copy(SampleImage(), Path.Combine(history, Id + ".png"));
        File.Copy(SampleImage(), Path.Combine(history, Id + ".thumb.png"));
        File.WriteAllText(Path.Combine(history, Id + ".json"),
            $$"""{"id":"{{Id}}","timestamp":"2026-12-26T12:00:00","kind":"Screen","width":100,"height":100,"bytes":1000}""");
        var (process, window) = app.Open("--history");
        int Opened() => app.ReadLog().Split("Archivo abierto").Length - 1;

        var card = PublishedApp.WaitFor("la captura", () => PublishedApp.Named(window, "Full screen"));
        card.SetFocus();
        // Con Intro y no con InvokePattern, que espera dos segundos entre una pulsación y otra.
        void Click() => Native.PressKey(window.Current.NativeWindowHandle, 0x0D /* VK_RETURN */);
        Click();
        Click();
        PublishedApp.WaitUntil("el editor", () => Opened() > 0);
        Thread.Sleep(1500); // el segundo editor, si lo hubiera, tardaría poco más que el primero
        Opened().ShouldBe(1);

        Click();
        PublishedApp.WaitUntil("otro editor al pulsar más tarde", () => Opened() == 2);
        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Sin poder guardar la configuración (p. ej. la bloquea otro programa), la app arranca igual.</summary>
    [Fact]
    public void App_starts_when_settings_cannot_be_saved() => app.Run(() =>
    {
        app.WriteSettings("{}");
        var settings = new FileInfo(Path.Combine(app.Folder, "Data", "settings.json")) { IsReadOnly = true };
        try
        {
            var resident = app.Launch("");
            PublishedApp.WaitUntil("el proceso residente", () =>
            {
                resident.HasExited.ShouldBeFalse(app.ReadLog());
                return app.ReadLog().Contains("residente iniciado", StringComparison.Ordinal);
            });
            app.Exit(resident);
        }
        finally
        {
            settings.IsReadOnly = false;
        }
    });

    private static nint WaitForDialog()
    {
        nint dialog = 0;
        PublishedApp.WaitUntil("el diálogo", () => (dialog = Native.FindWindowW("#32770", "SnapTools")) != 0);
        return dialog;
    }

    private static Color Pixel(BitmapSource image, int x, int y)
    {
        var bgra = new byte[4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), bgra, 4, 0);
        return Color.FromArgb(bgra[3], bgra[2], bgra[1], bgra[0]);
    }

    /// <summary>Un proyecto con la imagen en blanco y un rectángulo rojo en el centro.</summary>
    private string SampleProject()
    {
        var red = ArgbColor.FromRgb(255, 0, 0);
        var image = new PixelBuffer(300, 200);
        image.Data.AsSpan().Fill(255);
        return SaveProject("muestra", image, new ShapeObject(1, ShapeKind.Rectangle, new RectF(100, 50, 100, 100), new StrokeStyle(red, 4), FillMode.Both, red));
    }

    private string SaveProject(string name, PixelBuffer image, params Annotation[] annotations)
    {
        var path = Path.Combine(app.Folder, name + ProjectFile.Extension);
        var document = new EditorDocument(image, new CaptureInfo(DateTime.Now, CaptureKind.File));
        foreach (var annotation in annotations) document.History.Apply(document.State.Add(annotation));
        ProjectFile.Save(path, document);
        return path;
    }

    private string SampleImage()
    {
        var path = Path.Combine(app.Folder, "muestra.png");
        if (File.Exists(path)) return path;
        var pixels = new byte[640 * 400 * 4];
        new Random(1).NextBytes(pixels);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(640, 400, 96, 96, PixelFormats.Bgr32, null, pixels, 640 * 4)));
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }
}

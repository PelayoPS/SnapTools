using System.Net;
using System.Net.Sockets;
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

    /// <summary>T5.2: a todo lo que se llega con el teclado hay que poder ponerle nombre un lector de pantalla.</summary>
    [Theory]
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
        Native.CountSockets(process.Id).ShouldBe(0); // NFR-07

        app.Close(process, window);
        app.ShouldHaveNoErrors();
    });

    /// <summary>Solo con el teclado (NFR-09): elegir un objeto, borrarlo, deshacer y guardar.</summary>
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

    /// <summary>NFR-03 y NFR-07: menos de 40 MB en reposo y ninguna conexión de red.</summary>
    [Fact]
    public void Resident_is_light_offline_and_exits_on_command() => app.Run(() =>
    {
        var resident = app.Launch("--autostart");
        PublishedApp.WaitFor("el proceso residente", () => app.ReadLog().Contains("residente iniciado", StringComparison.Ordinal) ? app : null);
        Thread.Sleep(4000); // deja pasar las tareas de limpieza del arranque

        resident.Refresh();
        resident.HasExited.ShouldBeFalse();
        (resident.PrivateMemorySize64 / (1024 * 1024)).ShouldBeLessThan(40);
        Native.CountSockets(resident.Id).ShouldBe(0);

        app.Launch("--exit");
        resident.WaitForExit(10000).ShouldBeTrue("--exit cierra el proceso residente");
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

    private static Color Pixel(BitmapSource image, int x, int y)
    {
        var bgra = new byte[4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), bgra, 4, 0);
        return Color.FromArgb(bgra[3], bgra[2], bgra[1], bgra[0]);
    }

    /// <summary>Un proyecto con la imagen en blanco y un rectángulo rojo en el centro.</summary>
    private string SampleProject()
    {
        var path = Path.Combine(app.Folder, "muestra" + ProjectFile.Extension);
        var red = ArgbColor.FromRgb(255, 0, 0);
        var image = new PixelBuffer(300, 200);
        image.Data.AsSpan().Fill(255);
        var document = new EditorDocument(image, new CaptureInfo(DateTime.Now, CaptureKind.File));
        document.History.Apply(document.State.Add(new ShapeObject(document.NewId(), ShapeKind.Rectangle, new RectF(100, 50, 100, 100),
            new StrokeStyle(red, 4), FillMode.Both, red)), "muestra");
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

using Microsoft.Win32;
using Shouldly;
using SnapTools.Core.History;
using SnapTools.Core.Imaging;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using SnapTools.Services.Hotkeys;
using SnapTools.Services.Startup;
using SnapTools.Services.Storage;

namespace SnapTools.Effects.Tests;

/// <summary>Inicio con Windows, modo portable, temporales y nombres de archivo.</summary>
public sealed class ServicesTests : IDisposable
{
    /// <summary>Clave propia de cada test: nunca se toca la clave Run real.</summary>
    private readonly string _registryRoot = @"Software\SnapTools.Tests\" + Guid.NewGuid().ToString("N");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snaptools-fase5-" + Guid.NewGuid().ToString("N"));

    public ServicesTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_registryRoot, throwOnMissingSubKey: false);
        Directory.Delete(_folder, recursive: true);
    }

    private string? RunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_registryRoot + @"\Run");
        return key?.GetValue(RunKeyStartup.ValueName) as string;
    }

    // ---------------------------------------------------------------- Iniciar con Windows

    [Fact]
    public async Task Startup_is_registered_and_removed()
    {
        var startup = new RunKeyStartup(@"C:\Con espacios\SnapTools.exe", _registryRoot);
        startup.GetState().ShouldBe(StartupState.Disabled);

        (await startup.SetEnabledAsync(true)).ShouldBe(StartupState.Enabled);
        RunValue().ShouldBe("\"C:\\Con espacios\\SnapTools.exe\" --autostart");

        (await startup.SetEnabledAsync(false)).ShouldBe(StartupState.Disabled);
        RunValue().ShouldBeNull();
    }

    [Fact]
    public void Disabling_it_in_the_task_manager_is_detected_and_can_be_undone()
    {
        var startup = new RunKeyStartup(@"C:\SnapTools.exe", _registryRoot);
        startup.SetEnabled(true);
        using (var approved = Registry.CurrentUser.CreateSubKey(_registryRoot + @"\Explorer\StartupApproved\Run"))
        {
            approved.SetValue(RunKeyStartup.ValueName, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            startup.GetState().ShouldBe(StartupState.Enabled);
            approved.SetValue(RunKeyStartup.ValueName, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
        }
        startup.GetState().ShouldBe(StartupState.DisabledByUser);

        startup.SetEnabled(true);
        startup.GetState().ShouldBe(StartupState.Enabled);
    }

    [Fact]
    public void A_moved_program_repairs_its_entry_but_respects_another_copy()
    {
        var oldExe = Path.Combine(_folder, "antes", "SnapTools.exe");
        var newExe = Path.Combine(_folder, "SnapTools.exe");
        new RunKeyStartup(oldExe, _registryRoot).SetEnabled(true);
        var moved = new RunKeyStartup(newExe, _registryRoot);

        moved.RepairPath().ShouldBeTrue();
        RunValue()!.ShouldContain(newExe);

        // Otra copia que existe de verdad: no se le quita el sitio.
        Directory.CreateDirectory(Path.GetDirectoryName(oldExe)!);
        File.WriteAllText(oldExe, "");
        new RunKeyStartup(oldExe, _registryRoot).SetEnabled(true);
        moved.RepairPath().ShouldBeFalse();
        RunValue()!.ShouldContain(oldExe);
    }

    [Fact]
    public void Repairing_does_not_enable_startup_by_itself()
    {
        new RunKeyStartup(@"C:\SnapTools.exe", _registryRoot).RepairPath().ShouldBeFalse();
        RunValue().ShouldBeNull();
    }

    [Theory]
    [InlineData("\"C:\\a b\\SnapTools.exe\" --autostart", @"C:\a b\SnapTools.exe")]
    [InlineData(@"C:\a b\SnapTools.exe --autostart", @"C:\a b\SnapTools.exe")]
    [InlineData(@"C:\SnapTools.exe", @"C:\SnapTools.exe")]
    public void Executable_is_read_from_the_command(string command, string expected) =>
        RunKeyStartup.ExecutableOf(command).ShouldBe(expected);

    // ---------------------------------------------------------------- Modo portable

    [Theory]
    [InlineData(@"E:\SnapTools\Capturas", @"Capturas")]
    [InlineData(@"E:\SnapTools\a\b", @"a\b")]
    [InlineData(@"E:\Fotos", @"E:\Fotos")]
    [InlineData(@"E:\SnapTools-otra", @"E:\SnapTools-otra")]
    [InlineData(@"D:\SnapTools\Capturas", @"D:\SnapTools\Capturas")]
    public void Folders_inside_the_program_are_stored_relative(string folder, string expected) =>
        AppPaths.MakePortable(folder, @"E:\SnapTools\").ShouldBe(expected);

    [Fact]
    public void Relative_save_folder_is_resolved_against_the_program()
    {
        AppPaths.Resolve("Capturas").ShouldBe(Path.Combine(AppPaths.ExecutableDirectory, "Capturas"));
        AppPaths.Resolve(@"D:\Capturas").ShouldBe(@"D:\Capturas");
    }

    [Fact]
    public void Writable_check_leaves_no_files_behind()
    {
        AppPaths.IsWritable(_folder).ShouldBeTrue();
        Directory.EnumerateFileSystemEntries(_folder).ShouldBeEmpty();
        AppPaths.IsWritable(Path.Combine(_folder, "no|válida")).ShouldBeFalse();
    }

    // ---------------------------------------------------------------- Temporales

    [Fact]
    public void Old_temporary_images_are_deleted_and_recent_ones_kept()
    {
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        string Make(string name, TimeSpan age)
        {
            var path = Path.Combine(_folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
            File.SetLastWriteTimeUtc(path, now - age);
            return path;
        }
        var oldPin = Make("pin-1.raw", TimeSpan.FromHours(1));
        var newPin = Make("pin-2.raw", TimeSpan.FromMinutes(1));
        var oldDrag = Make(@"drag\a.png", TimeSpan.FromHours(30));
        var newDrag = Make(@"drag\b.png", TimeSpan.FromHours(3));

        TempFiles.Cleanup(_folder, now).ShouldBe(2);

        File.Exists(oldPin).ShouldBeFalse();
        File.Exists(newPin).ShouldBeTrue();
        File.Exists(oldDrag).ShouldBeFalse();
        File.Exists(newDrag).ShouldBeTrue();
        TempFiles.Cleanup(Path.Combine(_folder, "no-existe"), now).ShouldBe(0);
    }

    [Fact]
    public void A_recovered_copy_lasts_a_week_from_the_day_it_is_recovered()
    {
        var now = DateTime.Now;
        var orphan = Path.Combine(_folder, "editor-123.snapt");
        File.WriteAllText(orphan, "documento");
        File.SetLastWriteTime(orphan, now.AddDays(-30)); // vuelve de vacaciones y lo recupera
        var claimed = Path.Combine(_folder, "claimed");

        var recovered = RecoveryStore.Claim(orphan, claimed, now);

        File.Exists(orphan).ShouldBeFalse();
        RecoveryStore.IsClaimed(recovered, claimed).ShouldBeTrue();
        RecoveryStore.IsClaimed(orphan, claimed).ShouldBeFalse();
        RecoveryStore.Cleanup(claimed, now.ToUniversalTime().AddDays(6)).ShouldBe(0);
        File.ReadAllText(recovered).ShouldBe("documento");
        RecoveryStore.Cleanup(claimed, now.ToUniversalTime().AddDays(8)).ShouldBe(1);
        File.Exists(recovered).ShouldBeFalse();
    }

    [Fact]
    public void Only_own_temporary_paths_are_accepted()
    {
        TempFiles.Contains(TempFiles.NewPinPath()).ShouldBeTrue();
        TempFiles.Contains(Path.GetFullPath(AppPaths.TempDirectory) + @"-otra\x.raw").ShouldBeFalse();
        TempFiles.Contains(@"C:\Windows\win.ini").ShouldBeFalse();
    }

    // ---------------------------------------------------------------- Nombres de archivo

    [Fact]
    public void Template_accepts_english_and_spanish_tokens()
    {
        var info = new CaptureInfo(new DateTime(2026, 12, 24, 9, 5, 7), CaptureKind.Window, "app", "título", 96);
        const string expected = "2026-12-24_09-05-07_app_título_640x480_{contador}";
        FileNamer.Build("{fecha}_{hora}_{app}_{titulo_ventana}_{ancho}x{alto}_{contador}", info, 640, 480).ShouldBe(expected);
        FileNamer.Build("{date}_{TIME}_{app}_{window_title}_{width}x{height}_{Counter}", info, 640, 480).ShouldBe(expected);
    }

    [Theory]
    [InlineData("NUL", "_NUL")]
    [InlineData("com1.informe", "_com1.informe")]
    [InlineData("aux .txt", "_aux .txt")]
    [InlineData("Consola", "Consola")]
    [InlineData("COM10", "COM10")]
    public void Los_nombres_reservados_por_Windows_no_se_usan(string title, string expected) =>
        FileNamer.Build("{titulo_ventana}", new CaptureInfo(DateTime.Now, CaptureKind.Window, "app", title), 1, 1).ShouldBe(expected);

    [Fact]
    public void A_long_title_never_eats_the_rest_of_the_name()
    {
        var title = string.Concat(Enumerable.Repeat("😀 título ", 60));
        var info = new CaptureInfo(new DateTime(2026, 12, 24, 9, 5, 7), CaptureKind.Window, "app", title, 96);
        var name = FileNamer.Build("{titulo_ventana}_{fecha}_{contador}", info, 1, 1);
        name.Length.ShouldBeLessThanOrEqualTo(150);
        name.ShouldEndWith("_2026-12-24_{contador}");
        name.Where((c, i) => char.IsHighSurrogate(c) && (i + 1 == name.Length || !char.IsLowSurrogate(name[i + 1]))).ShouldBeEmpty();
        Path.GetFileName(FileNamer.UniquePath(_folder, name, ".png")).ShouldEndWith("_001.png");
    }

    // ---------------------------------------------------------------- Historial

    [Fact]
    public void History_entry_is_found_by_id()
    {
        var store = new HistoryStore(_folder);
        var entry = store.Add(new PixelBuffer(4, 4), new CaptureInfo(new DateTime(2026, 12, 24), CaptureKind.Region, "app", "x"), 10, long.MaxValue);
        store.TryGet(entry.Id).ShouldBe(entry);
        store.TryGet("no-existe").ShouldBeNull();
        File.Delete(store.ImagePath(entry.Id));
        store.TryGet(entry.Id).ShouldBeNull();
    }

    private static HistoryEntry AddTo(HistoryStore store) =>
        store.Add(new PixelBuffer(4, 4), new CaptureInfo(new DateTime(2026, 12, 24), CaptureKind.Region, "app", "x"), 100, long.MaxValue);

    /// <summary>Si la imagen no se puede borrar, tiene que seguir viéndose en el historial para volver a intentarlo.</summary>
    [Fact]
    public void An_image_in_use_stays_in_the_history()
    {
        var store = new HistoryStore(_folder);
        var entry = AddTo(store);
        using (File.Open(store.ImagePath(entry.Id), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            store.Delete(entry.Id).ShouldBeFalse();
            store.Clear();
            store.List().ShouldBe([entry]);
        }
        store.Delete(entry.Id).ShouldBeTrue();
        Directory.EnumerateFiles(_folder).ShouldBeEmpty();
    }

    [Fact]
    public void Clearing_the_history_also_deletes_images_without_metadata()
    {
        var store = new HistoryStore(_folder);
        var entry = AddTo(store);
        AddTo(store);
        File.Delete(Path.Combine(_folder, entry.Id + ".json"));
        File.WriteAllText(Path.Combine(_folder, "20260101-000000-000-abcd.png.tmp"), "a medias");
        var other = Path.Combine(_folder, "vacaciones.png");
        File.WriteAllText(other, "no es del historial");
        store.Clear();
        Directory.EnumerateFiles(_folder).ShouldBe([other]);
    }

    [Fact]
    public void Old_remains_are_deleted_and_recent_ones_may_be_a_capture_in_progress()
    {
        var store = new HistoryStore(_folder);
        var complete = AddTo(store);
        var orphan = AddTo(store);
        File.Delete(Path.Combine(_folder, orphan.Id + ".json"));

        store.DeleteOrphans(DateTime.UtcNow);
        File.Exists(store.ImagePath(orphan.Id)).ShouldBeTrue();

        store.DeleteOrphans(DateTime.UtcNow.AddHours(1));
        File.Exists(store.ImagePath(orphan.Id)).ShouldBeFalse();
        File.Exists(store.ThumbPath(orphan.Id)).ShouldBeFalse();
        store.List().ShouldBe([complete]);
    }

    // ---------------------------------------------------------------- Guardado rápido

    [Fact]
    public async Task Simultaneous_saves_get_different_names()
    {
        var settings = new Core.Settings.AppSettings { SaveFolder = _folder, FileNameTemplate = "captura" };
        var info = new CaptureInfo(new DateTime(2026, 12, 24), CaptureKind.Region);
        // Alguien abre los archivos mientras se guardan, como un antivirus: Windows no deja sustituir un archivo abierto.
        using var saved = new CancellationTokenSource();
        var watcher = Task.Run(() =>
        {
            while (!saved.IsCancellationRequested)
            {
                foreach (var file in Directory.EnumerateFiles(_folder, "*.png"))
                {
                    using var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    Thread.Sleep(2);
                }
            }
        }, TestContext.Current.CancellationToken);

        var paths = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => Task.Run(() => QuickSave.SaveAsync(new PixelBuffer(i, 1), info, settings))));
        await saved.CancelAsync();
        await watcher;

        paths.Distinct().Count().ShouldBe(12);
        var widths = new List<int>();
        foreach (var path in paths) widths.Add((await ImageDecoder.DecodeFileAsync(path)).Width);
        widths.ShouldBe(Enumerable.Range(1, 12)); // cada uno tiene su imagen, no la de otro
        Directory.EnumerateFiles(_folder).Count().ShouldBe(12); // sin temporales
    }

    [Fact]
    public async Task A_failed_save_leaves_no_empty_file()
    {
        // WebP no admite más de 16383 px de lado.
        await Should.ThrowAsync<Exception>(() => ImageEncoder.SaveNewAsync(new PixelBuffer(20000, 1), _folder, "larga", Core.Settings.ExportFormat.WebP));
        Directory.EnumerateFiles(_folder).ShouldBeEmpty();
    }

    /// <summary>De esto depende no abrir la ventana y esperar más para buscar versiones nuevas.</summary>
    [Theory]
    [InlineData(true, "--autostart")]
    [InlineData(false)]
    [InlineData(false, "--exit")]
    public void Knows_when_windows_opened_it_at_sign_in(bool expected, params string[] args) =>
        StartupService.IsSignInLaunch(args).ShouldBe(expected);

    [Theory]
    [InlineData(null, 26100, true)]   // Windows 11 actual sin tocar el ajuste: Recortes se queda la tecla
    [InlineData(null, 22000, false)]
    [InlineData(null, 19045, false)]
    [InlineData(1, 19045, true)]
    [InlineData(0, 26100, false)]
    public void Print_screen_is_reserved_by_default_in_current_windows(int? value, int build, bool reserved) =>
        Assert.Equal(reserved, PrintScreenKey.IsReserved(value, build));

    [Theory]
    [InlineData(22631, "ms-settings:easeofaccess-keyboard")]
    [InlineData(26300, "ms-settings:devices-keyboard")]
    public void Opens_the_windows_page_that_has_the_print_screen_option(int build, string page) =>
        PrintScreenKey.SettingsPage(build).ShouldBe(page);

    /// <summary>Sin este aviso, Impr Pant no llega a SnapTools hasta que se reinicia.</summary>
    [Fact]
    public void Notices_every_change_of_the_print_screen_option_and_nothing_else()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_registryRoot);
        using var changed = new SemaphoreSlim(0);
        using var watcher = new PrintScreenWatcher(_registryRoot, () => changed.Release());

        key.SetValue("KeyboardDelay", "1");
        changed.Wait(300, TestContext.Current.CancellationToken).ShouldBeFalse();
        foreach (int value in new[] { 0, 1 })
        {
            key.SetValue(PrintScreenKey.ValueName, value, RegistryValueKind.DWord);
            changed.Wait(5000, TestContext.Current.CancellationToken).ShouldBeTrue();
        }
        key.DeleteValue(PrintScreenKey.ValueName);
        changed.Wait(5000, TestContext.Current.CancellationToken).ShouldBeTrue();
    }
}

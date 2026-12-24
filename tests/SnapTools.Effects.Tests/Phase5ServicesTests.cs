using Microsoft.Win32;
using Shouldly;
using SnapTools.Core.Imaging;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using SnapTools.Services.Startup;
using SnapTools.Services.Storage;

namespace SnapTools.Effects.Tests;

/// <summary>Fase 5: inicio con Windows, modo portable, temporales y nombres de archivo.</summary>
public sealed class Phase5ServicesTests : IDisposable
{
    /// <summary>Clave propia de cada test: nunca se toca la clave Run real.</summary>
    private readonly string _registryRoot = @"Software\SnapTools.Tests\" + Guid.NewGuid().ToString("N");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snaptools-fase5-" + Guid.NewGuid().ToString("N"));

    public Phase5ServicesTests() => Directory.CreateDirectory(_folder);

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

    // ---------------------------------------------------------------- Iniciar con Windows (QOL-12)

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

    // ---------------------------------------------------------------- Modo portable (QOL-15)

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

    // ---------------------------------------------------------------- Temporales (§12.2)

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

    // ---------------------------------------------------------------- Nombres de archivo (SAV-05)

    [Fact]
    public void Template_accepts_english_and_spanish_tokens()
    {
        var info = new CaptureInfo(new DateTime(2026, 12, 24, 9, 5, 7), CaptureKind.Window, "app", "título", 96);
        const string expected = "2026-12-24_09-05-07_app_título_640x480_{contador}";
        FileNamer.Build("{fecha}_{hora}_{app}_{titulo_ventana}_{ancho}x{alto}_{contador}", info, 640, 480).ShouldBe(expected);
        FileNamer.Build("{date}_{TIME}_{app}_{window_title}_{width}x{height}_{Counter}", info, 640, 480).ShouldBe(expected);
    }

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
}

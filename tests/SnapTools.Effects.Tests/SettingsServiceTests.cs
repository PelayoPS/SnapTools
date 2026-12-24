using Shouldly;
using SnapTools.Core.Settings;
using SnapTools.Services.Settings;

namespace SnapTools.Effects.Tests;

/// <summary>settings.json compartido por varios procesos (residente, editores y configuración).</summary>
public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snaptools-settings-" + Guid.NewGuid().ToString("N"));

    private string File1 => Path.Combine(_folder, "settings.json");

    private SettingsService Open() => new(File1, action => action());

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void First_load_creates_the_file_with_defaults()
    {
        using var service = Open();
        service.Load().AfterCapture.ShouldBe(AfterCaptureAction.OpenEditor);
        File.Exists(File1).ShouldBeTrue();
        File.Exists(service.InvalidCopyPath).ShouldBeFalse();
    }

    [Fact]
    public void Two_processes_do_not_overwrite_each_other()
    {
        using var resident = Open();
        using var window = Open();
        resident.Load();
        window.Load(); // la ventana de configuración se queda abierta con lo que leyó aquí

        resident.Update(s => s.LastRegion = [10, 20, 300, 200]);
        window.Update(s => s.TimerSeconds = 7);

        using var check = Open();
        var saved = check.Load();
        saved.LastRegion.ShouldBe([10, 20, 300, 200]);
        saved.TimerSeconds.ShouldBe(7);
        window.Current.LastRegion.ShouldBe([10, 20, 300, 200]); // y la ventana ya conoce el cambio ajeno
    }

    [Fact]
    public async Task Simultaneous_changes_are_all_kept()
    {
        using (var first = Open())
        {
            first.Load();
            first.Update(s => s.HistoryMaxItems = 100);
        }
        // Cada hilo hace de proceso distinto: su propio servicio y el mismo archivo.
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(() =>
        {
            using var service = Open();
            service.Load();
            for (int i = 0; i < 25; i++) service.Update(s => s.HistoryMaxItems++);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

        using var check = Open();
        check.Load().HistoryMaxItems.ShouldBe(200);
    }

    [Fact]
    public void A_broken_file_is_kept_aside_before_writing_defaults()
    {
        Directory.CreateDirectory(_folder);
        const string broken = "{ \"timerSeconds\": 9, \"language\": ";
        File.WriteAllText(File1, broken);

        using var service = Open();
        service.Load().TimerSeconds.ShouldBe(new AppSettings().TimerSeconds);
        File.ReadAllText(service.InvalidCopyPath).ShouldBe(broken);
        File.ReadAllText(File1).ShouldContain("\"timerSeconds\"");
    }

    [Fact]
    public void Breaking_the_file_while_running_keeps_the_values_in_memory()
    {
        using var service = Open();
        service.Load();
        service.Update(s => s.TimerSeconds = 12);
        File.WriteAllText(File1, "{ roto");

        service.Update(s => s.AutoSave = true);

        service.Current.TimerSeconds.ShouldBe(12);
        File.ReadAllText(service.InvalidCopyPath).ShouldBe("{ roto");
        using var check = Open();
        check.Load().TimerSeconds.ShouldBe(12);
    }

    [Fact]
    public void A_locked_file_is_not_replaced_with_defaults()
    {
        using (var first = Open())
        {
            first.Load();
            first.Update(s => s.TimerSeconds = 15);
        }
        using var service = Open();
        using (new FileStream(File1, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            service.Load().TimerSeconds.ShouldBe(new AppSettings().TimerSeconds); // de momento, los predeterminados
        }
        using var check = Open();
        check.Load().TimerSeconds.ShouldBe(15); // el archivo sigue intacto
    }
}

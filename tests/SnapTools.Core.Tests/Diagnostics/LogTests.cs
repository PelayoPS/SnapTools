using SnapTools.Core.Diagnostics;
using Shouldly;
using Xunit;

namespace SnapTools.Core.Tests.Diagnostics;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GlobalStateCollection
{
    public const string Name = "Estado global (Log, Strings)";
}

[Collection(GlobalStateCollection.Name)]
public sealed class LogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SnapTools.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Log.MinimumLevel = LogLevel.Info;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Writes_lines_at_or_above_the_minimum_level()
    {
        Log.Initialize(_dir);
        Log.MinimumLevel = LogLevel.Info;
        Log.Debug("oculto");
        Log.Info("hola");
        Log.Warn("cuidado");
        Log.Error("fallo", new InvalidOperationException("boom"));

        Log.FilePath.ShouldBe(Path.Combine(_dir, "snaptools.log"));
        var text = File.ReadAllText(Log.FilePath!);
        text.ShouldNotContain("oculto");
        text.ShouldContain("[Info]");
        text.ShouldContain("hola");
        text.ShouldContain("[Warn]");
        text.ShouldContain("[Error]");
        text.ShouldContain("boom");
    }

    [Fact]
    public void Debug_level_is_written_when_enabled()
    {
        Log.Initialize(_dir);
        Log.MinimumLevel = LogLevel.Debug;
        Log.Debug("detalle");
        File.ReadAllText(Log.FilePath!).ShouldContain("[Debug]");
    }

    [Fact]
    public void Large_log_is_rotated_on_initialize()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "snaptools.log");
        File.WriteAllBytes(path, new byte[3 * 1024 * 1024]);

        Log.Initialize(_dir);

        File.Exists(Path.Combine(_dir, "snaptools.old.log")).ShouldBeTrue();
        File.Exists(path).ShouldBeFalse();
        Log.Info("nuevo");
        new FileInfo(path).Length.ShouldBeLessThan(1024);
    }

    [Fact]
    public void A_log_without_write_permission_does_not_break_the_app()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "snaptools.log");
        File.WriteAllText(path, "");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Log.Initialize(_dir);
            Should.NotThrow(() => Log.Info("no se puede escribir"));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    /// <summary>El residente y el editor escriben en el mismo archivo, a veces en el mismo instante.</summary>
    [Fact]
    public async Task A_line_is_not_lost_while_another_process_writes()
    {
        Log.Initialize(_dir);
        Log.Info("primera");
        Task write;
        using (new FileStream(Log.FilePath!, FileMode.Open, FileAccess.Write, FileShare.Read))
        {
            write = Task.Run(() => Log.Error("segunda"), TestContext.Current.CancellationToken);
            await Task.Delay(15, TestContext.Current.CancellationToken);
        }
        await write;
        File.ReadAllText(Log.FilePath!).ShouldContain("segunda");
    }

    [Fact]
    public void PerfTimer_measures_elapsed_time()
    {
        var timer = PerfTimer.Start();
        Thread.Sleep(20);
        timer.ElapsedMs.ShouldBeGreaterThanOrEqualTo(15);
        PerfTimer.FromTimestamp(timer.StartTimestamp).ElapsedMs.ShouldBeGreaterThanOrEqualTo(timer.ElapsedMs - 1);
    }
}

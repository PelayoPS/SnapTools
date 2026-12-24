using System.Diagnostics;
using Shouldly;
using SnapTools.Core.Imaging;
using SnapTools.Services.Ipc;

namespace SnapTools.Effects.Tests;

/// <summary>Canal por el que el residente pasa la captura al proceso del editor (ADR-011).</summary>
public sealed class ImageChannelTests
{
    /// <summary>Lo que espera el editor de verdad: el usuario puede tardar en elegir la región.</summary>
    private static readonly TimeSpan s_editorTimeout = TimeSpan.FromMinutes(30);

    private readonly string _pipe = ImageChannel.NewPipeName();

    [Fact]
    public async Task The_image_and_its_data_arrive_intact()
    {
        var image = new PixelBuffer(700, 500) { SourceDpi = 144 };
        new Random(5).NextBytes(image.Data);
        var info = new CaptureInfo(new DateTime(2026, 12, 24, 10, 30, 0), CaptureKind.Window, "app", "Título «raro»", 144);

        using var server = new ImageChannel.Server(_pipe);
        var receive = ImageChannel.ReceiveAsync(_pipe, s_editorTimeout);
        await server.SendImageAsync(image, info, TimeSpan.FromSeconds(10));

        var received = (await receive).ShouldNotBeNull();
        received.Info.ShouldBe(info);
        received.Image.SourceDpi.ShouldBe(144);
        received.Image.Data.AsSpan().SequenceEqual(image.Data).ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)] // Esc en el overlay
    [InlineData(false)] // el residente se cierra
    public async Task The_editor_exits_when_the_capture_is_cancelled(bool cancel)
    {
        using var server = new ImageChannel.Server(_pipe);
        var receive = ImageChannel.ReceiveAsync(_pipe, s_editorTimeout);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        receive.IsCompleted.ShouldBeFalse();

        if (cancel) server.Cancel();
        else server.Dispose();
        (await receive.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    /// <summary>Esc antes de que el proceso del editor haya arrancado: se quedaba media hora intentando conectar.</summary>
    [Fact]
    public async Task The_editor_does_not_wait_for_a_capture_cancelled_before_it_started()
    {
        new ImageChannel.Server(_pipe).Cancel();
        var clock = Stopwatch.StartNew();
        (await ImageChannel.ReceiveAsync(_pipe, s_editorTimeout).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBeNull();
        clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }
}

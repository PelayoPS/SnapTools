using Shouldly;
using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Interop;
using SnapTools.Overlay;

namespace SnapTools.Effects.Tests;

/// <summary>Barra de modos del overlay (OVL-09), con el ratón y con las teclas 1 a 5.</summary>
[Collection(HiddenDesktop.Collection)]
public sealed class OverlayModeBarTests
{
    private static readonly PixelRect s_left = new(0, 0, 800, 600), s_right = new(800, 0, 800, 600);
    private static readonly PixelRect s_both = new(0, 0, 1600, 600);
    private static readonly PixelPoint s_onLeft = new(100, 500), s_onRight = new(900, 500);

    /// <summary>Ocupa todo el monitor izquierdo, también lo que queda detrás de la barra.</summary>
    private static readonly WindowInfo s_window = new(1, "Ventana", "clase", 1, s_left, IsMinimized: false);

    private static OverlayStage TwoMonitors(PixelPoint mouse, OverlayMode mode = OverlayMode.Region) =>
        new(new OverlayOptions(mode), mouse, [s_window], (s_left, 96), (s_right, 144));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Monitor_buttons_capture_without_choosing_anything_else(bool keyboard) => HiddenDesktop.Run(() =>
    {
        // Cada monitor tiene la barra a su escala, y "este monitor" es el del ratón.
        foreach (var (command, key, mouse, kind, area) in new[]
        {
            (ModeCommand.Screen, '3', s_onLeft, CaptureKind.Screen, s_left),
            (ModeCommand.Screen, '3', s_onRight, CaptureKind.Screen, s_right),
            (ModeCommand.AllScreens, '4', s_onRight, CaptureKind.AllScreens, s_both),
        })
        {
            using var stage = TwoMonitors(mouse);
            if (keyboard)
            {
                stage.Overlay.OnKeyDown(key);
            }
            else
            {
                stage.MoveTo(stage.ButtonOf(command));
                stage.Overlay.HoverRect.ShouldBe(area, "se resalta lo que se va a capturar");
                stage.Click(stage.ButtonOf(command));
            }
            stage.Result.ShouldBe(new OverlayResult(OverlayAction.Confirm, OverlayMode.Region, kind, area, null));
        }
    });

    [Fact]
    public void Clicks_on_the_bar_never_reach_the_window_behind() => HiddenDesktop.Run(() =>
    {
        using var stage = TwoMonitors(s_onLeft);

        stage.Click(stage.ButtonOf(ModeCommand.Window));
        stage.Overlay.Mode.ShouldBe(OverlayMode.Window);
        stage.Result.ShouldBeNull("el clic que cambia de modo no captura");

        var bar = stage.Overlay.ModeBar().Bounds;
        stage.Click(bar.TopLeft); // el margen de la barra es del primer botón
        stage.Overlay.Mode.ShouldBe(OverlayMode.Region);
        stage.Overlay.HasSelection.ShouldBeFalse();

        stage.Overlay.OnKeyDown('2');
        stage.Overlay.Mode.ShouldBe(OverlayMode.Window);
        stage.Click(new PixelPoint(bar.X - 1, bar.Y));
        stage.Result.ShouldBe(new OverlayResult(OverlayAction.Confirm, OverlayMode.Window, CaptureKind.Window, s_left, s_window));
    });

    [Fact]
    public void Releasing_outside_the_button_cancels_the_click() => HiddenDesktop.Run(() =>
    {
        using var stage = TwoMonitors(s_onLeft, OverlayMode.Window);
        stage.MoveTo(stage.ButtonOf(ModeCommand.Cancel));
        stage.Press();
        stage.MoveTo(s_onLeft);
        stage.Release();

        stage.Result.ShouldBeNull();
        stage.Overlay.IsOpen.ShouldBeTrue();
    });

    [Fact]
    public void Bar_leaves_while_dragging_and_comes_back_when_the_selection_is_cleared() => HiddenDesktop.Run(() =>
    {
        using var stage = TwoMonitors(new PixelPoint(100, 100));
        var place = stage.Overlay.ModeBar().Bounds;
        s_left.Contains(place).ShouldBeTrue();
        stage.Overlay.HintRect().Top.ShouldBeGreaterThan(place.Bottom);

        stage.Press();
        stage.MoveTo(place.Center); // la región puede pasar por donde estaba la barra
        stage.Overlay.ModeBar().Bounds.IsEmpty.ShouldBeTrue();
        stage.MoveTo(new PixelPoint(700, 400));
        stage.Release();
        stage.Overlay.Selection.ShouldBe(PixelRect.FromEdges(100, 100, 701, 401));
        stage.Overlay.ModeBar().Bounds.IsEmpty.ShouldBeTrue();

        stage.Overlay.OnRightUp();
        stage.Overlay.ModeBar().Bounds.ShouldBe(place);
        stage.Result.ShouldBeNull();
    });

    [Theory]
    [InlineData(OverlayMode.Region)]
    [InlineData(OverlayMode.Window)]
    public void Timer_remembers_the_mode(OverlayMode mode) => HiddenDesktop.Run(() =>
    {
        using var stage = TwoMonitors(s_onLeft, mode);
        stage.Click(stage.ButtonOf(ModeCommand.Timer));
        stage.Result.ShouldNotBeNull().Action.ShouldBe(OverlayAction.Timer);
        stage.Result.Mode.ShouldBe(mode);
        stage.Overlay.IsOpen.ShouldBeFalse();
    });

    [Fact]
    public void With_one_monitor_there_is_no_button_for_all_of_them() => HiddenDesktop.Run(() =>
    {
        using var stage = new OverlayStage(new OverlayOptions(), s_onLeft, [s_window], (s_left, 96));
        stage.Overlay.ModeButtons.ShouldNotContain(b => b.Command == ModeCommand.AllScreens);
        stage.MoveTo(stage.ButtonOf(ModeCommand.Timer));
        stage.Overlay.ModeHover.ShouldNotBeNull().Command.ShouldBe(ModeCommand.Timer);

        stage.Overlay.OnKeyDown('4'); // la tecla sigue valiendo
        stage.Result.ShouldBe(new OverlayResult(OverlayAction.Confirm, OverlayMode.Region, CaptureKind.Screen, s_left, null));
    });

    [Fact]
    public void Bar_can_be_turned_off() => HiddenDesktop.Run(() =>
    {
        using var stage = new OverlayStage(new OverlayOptions(ShowModeBar: false), s_onLeft, [s_window], (s_left, 96));
        stage.Overlay.ModeBar().Bounds.IsEmpty.ShouldBeTrue();
        stage.Overlay.HintRect().Top.ShouldBe(20);
        stage.Overlay.OnKeyDown(VK.NUMPAD0 + 2);
        stage.Overlay.Mode.ShouldBe(OverlayMode.Window);
    });

    /// <summary>Sin ventana debajo, lo que se captura es el monitor: el historial decía "Región".</summary>
    [Fact]
    public void Clicking_the_desktop_in_window_mode_captures_the_monitor() => HiddenDesktop.Run(() =>
    {
        using var stage = TwoMonitors(s_onRight, OverlayMode.Window);
        stage.Click(s_onRight);
        stage.Result.ShouldBe(new OverlayResult(OverlayAction.Confirm, OverlayMode.Window, CaptureKind.Screen, s_right, null));
    });
}

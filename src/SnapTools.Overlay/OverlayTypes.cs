using SnapTools.Capture;
using SnapTools.Core.Geometry;

namespace SnapTools.Overlay;

public enum OverlayMode { Region, Window }

public enum OverlayAction
{
    /// <summary>Enter, doble clic o clic en modo ventana: se aplica la acción post-captura configurada.</summary>
    Confirm,
    /// <summary>Ctrl+C: copiar directamente al portapapeles (OVL-06).</summary>
    Copy,
    Cancel,
}

/// <summary>Resultado del overlay. <see cref="Region"/> en coordenadas del escritorio virtual.</summary>
public sealed record OverlayResult(OverlayAction Action, PixelRect Region, WindowInfo? Window);

public sealed record OverlayOptions(
    OverlayMode InitialMode = OverlayMode.Region,
    bool ShowMagnifier = true,
    bool ConfirmOnMouseUp = false);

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
    /// <summary>Barra rápida (OVL-07) o Ctrl+S: guardar en la carpeta.</summary>
    Save,
    /// <summary>Barra rápida: abrir el editor, sea cual sea la acción configurada.</summary>
    Edit,
    /// <summary>Barra rápida o T: extraer el texto (QOL-08).</summary>
    Ocr,
    /// <summary>Barra rápida o P: fijar en pantalla (QOL-07).</summary>
    Pin,
}

/// <summary>Resultado del overlay. <see cref="Region"/> en coordenadas del escritorio virtual.</summary>
public sealed record OverlayResult(OverlayAction Action, PixelRect Region, WindowInfo? Window);

public sealed record OverlayOptions(
    OverlayMode InitialMode = OverlayMode.Region,
    bool ShowMagnifier = true,
    bool ConfirmOnMouseUp = false,
    bool ShowQuickBar = true,
    bool SnapToEdges = true,
    string? Purpose = null);

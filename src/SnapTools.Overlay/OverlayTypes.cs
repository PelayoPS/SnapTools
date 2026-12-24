using SnapTools.Capture;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;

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
    /// <summary>Barra de modos (OVL-09): esperar lo que dure el temporizador (CAP-08) y volver a abrir el overlay.</summary>
    Timer,
}

/// <summary>Botones de la barra de modos (OVL-09). Los cinco primeros responden también a las teclas 1 a 5.</summary>
internal enum ModeCommand { Region, Window, Screen, AllScreens, Timer, Cancel }

/// <summary>Resultado del overlay.</summary>
/// <param name="Mode">Modo en el que estaba, para volver a él después del temporizador.</param>
/// <param name="Region">En coordenadas del escritorio virtual.</param>
/// <param name="Window">La ventana capturada, solo si <paramref name="Kind"/> es <see cref="CaptureKind.Window"/>.</param>
public sealed record OverlayResult(OverlayAction Action, OverlayMode Mode, CaptureKind Kind, PixelRect Region, WindowInfo? Window);

public sealed record OverlayOptions(
    OverlayMode InitialMode = OverlayMode.Region,
    bool ShowMagnifier = true,
    bool ConfirmOnMouseUp = false,
    bool ShowQuickBar = true,
    bool SnapToEdges = true,
    bool ShowModeBar = true,
    int TimerSeconds = 3);

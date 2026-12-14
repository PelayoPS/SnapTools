using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;

namespace SnapTools.Editor;

/// <summary>
/// Servicios que el proceso anfitrión presta al editor (portapapeles, guardado, ajustes).
/// El editor no conoce Win32 ni el sistema de archivos: así se puede probar y reutilizar.
/// </summary>
public interface IEditorHost
{
    AppSettings Settings { get; }

    /// <summary>Guarda los ajustes del editor (estilos por herramienta, colores recientes, tema).</summary>
    void SaveSettings();

    bool CopyImage(PixelBuffer image);

    /// <summary>Guarda en la carpeta de capturas y devuelve la ruta.</summary>
    Task<string> QuickSaveAsync(PixelBuffer image, CaptureInfo info);
}

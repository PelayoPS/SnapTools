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

    /// <summary>Diálogo "Guardar como…" (SAV-01) y guardado; null si se cancela.</summary>
    Task<string?> SaveAsAsync(nint owner, PixelBuffer image, CaptureInfo info);

    /// <summary>PNG temporal con el nombre de la plantilla, para arrastrar y soltar (SAV-08).</summary>
    Task<string> CreateDragFileAsync(PixelBuffer image, CaptureInfo info);

    void ShowInFolder(string path);

    void OpenWith(nint owner, string path);
}

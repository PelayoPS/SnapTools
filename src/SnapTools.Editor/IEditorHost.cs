using SnapTools.Core.Document;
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

    /// <summary>
    /// Diálogo "Guardar como…" y guardado; null si se cancela. Como imagen se usa
    /// <paramref name="render"/>; como proyecto .snapt, el documento editable.
    /// </summary>
    Task<string?> SaveAsAsync(nint owner, EditorDocument document, Func<PixelBuffer> render);

    /// <summary>Diálogo "Abrir": abre la imagen o el proyecto en un editor nuevo.</summary>
    void OpenFileDialog(nint owner);

    /// <summary>
    /// Empieza otra captura. La ventana <paramref name="owner"/> se minimiza para no salir en ella, y
    /// vuelve si se cancela o si la captura no se abre en otro editor.
    /// </summary>
    void NewCapture(nint owner);

    /// <summary>Fija la imagen en pantalla; la ventana la mantiene el proceso residente.</summary>
    void Pin(PixelBuffer image);

    /// <summary>Reconoce el texto, lo copia y devuelve el mensaje para el usuario.</summary>
    Task<string> ExtractTextAsync(PixelBuffer image);

    /// <summary>Copia de seguridad del documento para recuperarlo tras un cierre inesperado.</summary>
    void SaveRecovery(EditorDocument document);

    /// <summary>El editor se ha cerrado bien: se borra la copia de recuperación.</summary>
    void ClearRecovery();

    /// <summary>PNG temporal con el nombre de la plantilla, para arrastrar y soltar.</summary>
    Task<string> CreateDragFileAsync(PixelBuffer image, CaptureInfo info);

    void ShowInFolder(string path);

    void OpenWith(nint owner, string path);
}

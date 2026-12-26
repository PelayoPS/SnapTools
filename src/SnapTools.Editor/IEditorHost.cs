using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Settings;

namespace SnapTools.Editor;

/// <summary>Qué hacer con los cambios sin guardar al cerrar.</summary>
public enum UnsavedChoice { Cancel, Save, SaveAs, Discard }

/// <summary>
/// Servicios que el proceso anfitrión presta al editor (portapapeles, guardado, ajustes).
/// El editor no conoce Win32 ni el sistema de archivos: así se puede probar y reutilizar.
/// </summary>
public interface IEditorHost
{
    /// <summary>Lo último guardado por cualquier ventana. Solo para leer: se cambia con <see cref="SaveSettings"/>.</summary>
    AppSettings Settings { get; }

    /// <summary>Aplica un cambio sobre lo último guardado y lo guarda.</summary>
    void SaveSettings(Action<AppSettings> change);

    /// <summary>Se va a cerrar el editor con cambios sin guardar: pregunta qué hacer con ellos.</summary>
    UnsavedChoice AskUnsaved(nint owner);

    /// <summary>La ventana se queda abierta porque no se han guardado ni descartado los cambios.</summary>
    void CloseRefused(nint window);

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

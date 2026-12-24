using SnapTools.Core.Document;
using SnapTools.Core.Localization;
using SnapTools.Interop;
using SnapTools.Services.Export;

namespace SnapTools.App;

/// <summary>Diálogo "Abrir" para imágenes y proyectos (QOL-10), común a la bandeja y al editor.</summary>
internal static class ImageFileDialog
{
    /// <param name="folder">Carpeta inicial; si no existe, decide Windows.</param>
    public static string? Pick(nint owner, string? folder)
    {
        var patterns = string.Join(';', ImageDecoder.Extensions.Append(ProjectFile.Extension).Select(e => "*" + e));
        return ShellDialogs.OpenFile(owner, Strings.OpenImageTitle, Directory.Exists(folder) ? folder : null,
        [
            new(Strings.ImagesAndProjects, patterns, ".png"),
            new(Strings.FormatProject, "*" + ProjectFile.Extension, ProjectFile.Extension),
        ]);
    }

    public static bool CanOpen(string path) => ImageDecoder.IsSupported(path) || ProjectFile.IsProject(path);
}

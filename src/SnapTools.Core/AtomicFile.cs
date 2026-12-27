namespace SnapTools.Core;

/// <summary>Escribe aparte y sustituye el archivo al final: nunca queda uno a medias.</summary>
public static class AtomicFile
{
    /// <param name="write">Escribe el contenido en la ruta temporal que recibe.</param>
    public static void Write(string path, Action<string> write)
    {
        var temp = path + ".tmp";
        try
        {
            write(temp);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}

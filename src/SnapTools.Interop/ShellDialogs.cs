using System.Runtime.InteropServices;

namespace SnapTools.Interop;

/// <summary>
/// Diálogos y acciones de Shell sin WinRT ni COM manual: funcionan igual en el
/// proceso residente (Win32 puro) y en el editor, y son compatibles con Native AOT.
/// </summary>
public static unsafe partial class ShellDialogs
{
    [StructLayout(LayoutKind.Sequential)]
    private struct OPENFILENAMEW
    {
        public uint lStructSize;
        public nint hwndOwner;
        public nint hInstance;
        public char* lpstrFilter;
        public char* lpstrCustomFilter;
        public uint nMaxCustFilter;
        public uint nFilterIndex;
        public char* lpstrFile;
        public uint nMaxFile;
        public char* lpstrFileTitle;
        public uint nMaxFileTitle;
        public char* lpstrInitialDir;
        public char* lpstrTitle;
        public uint Flags;
        public ushort nFileOffset;
        public ushort nFileExtension;
        public char* lpstrDefExt;
        public nint lCustData;
        public nint lpfnHook;
        public char* lpTemplateName;
        public nint pvReserved;
        public uint dwReserved;
        public uint FlagsEx;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OPENASINFO
    {
        public char* pcszFile;
        public char* pcszClass;
        public uint oaifInFlags;
    }

    private const uint OFN_OVERWRITEPROMPT = 0x2, OFN_HIDEREADONLY = 0x4, OFN_NOCHANGEDIR = 0x8,
        OFN_PATHMUSTEXIST = 0x800, OFN_FILEMUSTEXIST = 0x1000, OFN_EXPLORER = 0x80000;

    private const uint OAIF_ALLOW_REGISTRATION = 0x1, OAIF_EXEC = 0x4;

    [LibraryImport("comdlg32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSaveFileNameW(OPENFILENAMEW* ofn);

    [LibraryImport("comdlg32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetOpenFileNameW(OPENFILENAMEW* ofn);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenWithDialog(nint hwnd, OPENASINFO* info);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ILCreateFromPathW(string path);

    [LibraryImport("shell32.dll")]
    private static partial void ILFree(nint pidl);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenFolderAndSelectItems(nint pidlFolder, uint count, nint* children, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint coInit);

    /// <summary>Un filtro del diálogo: nombre visible y patrón (p. ej. "PNG", "*.png").</summary>
    public readonly record struct FileFilter(string Name, string Pattern, string Extension);

    private static string FilterText(IReadOnlyList<FileFilter> filters) =>
        string.Concat(filters.Select(f => $"{f.Name} ({f.Pattern})\0{f.Pattern}\0")) + "\0";

    /// <summary>
    /// Diálogo nativo "Guardar como". Devuelve la ruta (con la extensión del filtro elegido si el
    /// usuario no escribió una válida) y el índice del filtro (base 0), o null si se cancela.
    /// </summary>
    public static (string Path, int FilterIndex)? SaveFile(nint owner, string title, string? initialFolder, string fileName,
        IReadOnlyList<FileFilter> filters, int filterIndex)
    {
        var filterText = FilterText(filters);
        var buffer = new char[32768];
        fileName.AsSpan(0, Math.Min(fileName.Length, buffer.Length - 1)).CopyTo(buffer);
        var defExt = filters.Count > 0 ? filters[Math.Clamp(filterIndex, 0, filters.Count - 1)].Extension.TrimStart('.') : "";

        fixed (char* pFilter = filterText)
        fixed (char* pFile = buffer)
        fixed (char* pTitle = title)
        fixed (char* pDir = initialFolder)
        fixed (char* pExt = defExt)
        {
            var ofn = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = pFilter,
                nFilterIndex = (uint)(filterIndex + 1),
                lpstrFile = pFile,
                nMaxFile = (uint)buffer.Length,
                lpstrInitialDir = string.IsNullOrEmpty(initialFolder) ? null : pDir,
                lpstrTitle = pTitle,
                lpstrDefExt = defExt.Length == 0 ? null : pExt,
                Flags = OFN_OVERWRITEPROMPT | OFN_HIDEREADONLY | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST | OFN_EXPLORER,
            };
            if (!GetSaveFileNameW(&ofn)) return null;

            var path = new string(pFile);
            int index = Math.Clamp((int)ofn.nFilterIndex - 1, 0, Math.Max(0, filters.Count - 1));
            if (filters.Count > 0)
            {
                // Si la extensión escrita no es de ningún filtro, se añade la del filtro elegido.
                var ext = Path.GetExtension(path);
                bool known = filters.Any(f => f.Pattern.Split(';').Any(p => p.TrimStart('*').Equals(ext, StringComparison.OrdinalIgnoreCase)));
                if (!known) path += filters[index].Extension;
            }
            return (path, index);
        }
    }

    /// <summary>Diálogo nativo "Abrir". Devuelve la ruta elegida o null si se cancela.</summary>
    public static string? OpenFile(nint owner, string title, string? initialFolder, IReadOnlyList<FileFilter> filters)
    {
        var filterText = FilterText(filters);
        var buffer = new char[32768];
        fixed (char* pFilter = filterText)
        fixed (char* pFile = buffer)
        fixed (char* pTitle = title)
        fixed (char* pDir = initialFolder)
        {
            var ofn = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = pFilter,
                nFilterIndex = 1,
                lpstrFile = pFile,
                nMaxFile = (uint)buffer.Length,
                lpstrInitialDir = string.IsNullOrEmpty(initialFolder) ? null : pDir,
                lpstrTitle = pTitle,
                Flags = OFN_HIDEREADONLY | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST | OFN_FILEMUSTEXIST | OFN_EXPLORER,
            };
            return GetOpenFileNameW(&ofn) ? new string(pFile) : null;
        }
    }

    /// <summary>Abre un archivo, una carpeta o una dirección con el programa que tenga asignado Windows.</summary>
    public static void Open(string target, string? parameters = null) =>
        Shell32.ShellExecuteW(0, "open", target, parameters, null, SW.SHOWNORMAL);

    /// <summary>Abre una carpeta en el Explorador; si no existe, la crea.</summary>
    public static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Open(path);
    }

    /// <summary>Abre el Explorador con el archivo seleccionado.</summary>
    public static void ShowInFolder(string path)
    {
        CoInitializeEx(0, 0x2); // STA; si ya estaba inicializado devuelve S_FALSE o RPC_E_CHANGED_MODE.
        nint pidl = ILCreateFromPathW(Path.GetFullPath(path));
        if (pidl == 0)
        {
            Open(Path.GetDirectoryName(path) ?? path);
            return;
        }
        try
        {
            SHOpenFolderAndSelectItems(pidl, 0, null, 0);
        }
        finally
        {
            ILFree(pidl);
        }
    }

    /// <summary>Diálogo "Abrir con…" de Windows.</summary>
    public static void OpenWith(nint owner, string path)
    {
        fixed (char* pFile = path)
        {
            var info = new OPENASINFO { pcszFile = pFile, oaifInFlags = OAIF_ALLOW_REGISTRATION | OAIF_EXEC };
            SHOpenWithDialog(owner, &info);
        }
    }

    // ---------------------------------------------------------------- Selector de carpeta

    [StructLayout(LayoutKind.Sequential)]
    private struct BROWSEINFOW
    {
        public nint hwndOwner;
        public nint pidlRoot;
        public char* pszDisplayName;
        public char* lpszTitle;
        public uint ulFlags;
        public delegate* unmanaged<nint, uint, nint, nint, int> lpfn;
        public nint lParam;
        public int iImage;
    }

    private const uint BIF_RETURNONLYFSDIRS = 0x1, BIF_EDITBOX = 0x10, BIF_NEWDIALOGSTYLE = 0x40;
    private const uint BFFM_INITIALIZED = 1, BFFM_SETSELECTIONW = 0x400 + 103;

    [LibraryImport("shell32.dll")]
    private static partial nint SHBrowseForFolderW(BROWSEINFOW* info);

    [LibraryImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SHGetPathFromIDListW(nint pidl, char* path);

    [UnmanagedCallersOnly]
    private static int BrowseCallback(nint hwnd, uint msg, nint lParam, nint data)
    {
        if (msg == BFFM_INITIALIZED && data != 0) User32.SendMessageW(hwnd, BFFM_SETSELECTIONW, 1, data);
        return 0;
    }

    /// <summary>Elige una carpeta (SHBrowseForFolder, sin COM manual). Devuelve null si se cancela.</summary>
    public static string? PickFolder(nint owner, string title, string? initialFolder)
    {
        var display = stackalloc char[260];
        var path = stackalloc char[1024];
        fixed (char* titlePtr = title)
        fixed (char* initial = initialFolder ?? string.Empty)
        {
            var info = new BROWSEINFOW
            {
                hwndOwner = owner,
                pszDisplayName = display,
                lpszTitle = titlePtr,
                ulFlags = BIF_RETURNONLYFSDIRS | BIF_EDITBOX | BIF_NEWDIALOGSTYLE,
                lpfn = &BrowseCallback,
                lParam = string.IsNullOrEmpty(initialFolder) ? 0 : (nint)initial,
            };
            nint pidl = SHBrowseForFolderW(&info);
            if (pidl == 0) return null;
            try
            {
                return SHGetPathFromIDListW(pidl, path) ? new string(path) : null;
            }
            finally
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }
    }
}

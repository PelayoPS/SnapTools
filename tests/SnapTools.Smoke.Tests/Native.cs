using System.Runtime.InteropServices;

namespace SnapTools.Smoke.Tests;

internal static unsafe partial class Native
{
    public const uint GENERIC_ALL = 0x10000000;

    [StructLayout(LayoutKind.Sequential)]
    public struct STARTUPINFO
    {
        public int cb;
        public char* lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION
    {
        public nint process, thread;
        public int processId, threadId;
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetThreadDesktop(nint desktop);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseDesktop(nint desktop);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CreateProcessW(string? application, char* commandLine, nint processSecurity, nint threadSecurity,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, nint environment, string directory, in STARTUPINFO startup, out PROCESS_INFORMATION info);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [LibraryImport("user32.dll")]
    private static partial nint FindWindowExW(nint parent, nint after, nint className, nint title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    /// <summary>Ventana principal visible de un proceso, en el escritorio del hilo que llama; 0 si no tiene.</summary>
    public static nint FindVisibleWindow(int processId)
    {
        for (nint hwnd = FindWindowExW(0, 0, 0, 0); hwnd != 0; hwnd = FindWindowExW(0, hwnd, 0, 0))
        {
            GetWindowThreadProcessId(hwnd, out int owner);
            if (owner == processId && IsWindowVisible(hwnd)) return hwnd;
        }
        return 0;
    }

    /// <summary>Ventana de esa clase en el escritorio del hilo que llama, sea del proceso que sea; 0 si no hay.</summary>
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowW(string className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hwnd);

    /// <summary>Pulsa uno de los botones de un diálogo de opciones (TaskDialog), contando desde 0.</summary>
    public static void ChooseInDialog(nint dialog, int choice) => PostMessageW(dialog, 0x0466 /* TDM_CLICK_BUTTON */, 100 + choice, 0);

    /// <summary>Cierra un diálogo sin elegir nada.</summary>
    public static void CancelDialog(nint dialog) => PostMessageW(dialog, 0x0466, 2 /* IDCANCEL */, 0);

    // ---------------------------------------------------------------- Teclado

    private const uint WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101;

    /// <summary>Pulsa una tecla en una ventana Win32 del residente.</summary>
    public static void PostKey(nint window, int key) => PostMessageW(window, WM_KEYDOWN, key, 1);

    [LibraryImport("user32.dll")]
    private static partial int GetClassNameW(nint hwnd, char* name, int length);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> callback, nint state);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachThreadInput(uint thread, uint other, [MarshalAs(UnmanagedType.Bool)] bool attach);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState(byte* state);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    /// <summary>
    /// Pulsa una tecla en una ventana de WinUI. SendInput solo llega al escritorio que se ve, así que se
    /// envían los mensajes a la ventana que recibe la entrada, con Ctrl marcado en el estado de su hilo.
    /// </summary>
    public static void PressKey(nint window, int key, bool ctrl = false)
    {
        const int VK_CONTROL = 0x11;
        nint site = 0;
        EnumChildWindows(window, &FindInputSite, (nint)(&site));
        if (site == 0) throw new InvalidOperationException("La ventana no tiene InputSite.");

        uint thread = GetWindowThreadProcessId(window, out _), current = GetCurrentThreadId();
        var state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        AttachThreadInput(current, thread, true);
        try
        {
            state[VK_CONTROL] = (byte)(ctrl ? 0x80 : 0);
            SetKeyboardState(state);
            PostMessageW(site, WM_KEYDOWN, key, 1);
            Thread.Sleep(100); // el estado de las teclas se lee al atender el mensaje
            PostMessageW(site, WM_KEYUP, key, unchecked((nint)0xC0000001));
            Thread.Sleep(50);
            state[VK_CONTROL] = 0;
            SetKeyboardState(state);
        }
        finally
        {
            AttachThreadInput(current, thread, false);
        }

        [UnmanagedCallersOnly]
        static int FindInputSite(nint child, nint found)
        {
            var name = stackalloc char[64];
            int length = GetClassNameW(child, name, 64);
            if (!new ReadOnlySpan<char>(name, length).Contains("InputSite", StringComparison.Ordinal)) return 1;
            *(nint*)found = child;
            return 0;
        }
    }

    // ---------------------------------------------------------------- Red

    [LibraryImport("iphlpapi.dll")]
    private static partial uint GetExtendedTcpTable(byte* table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    [LibraryImport("iphlpapi.dll")]
    private static partial uint GetExtendedUdpTable(byte* table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    /// <summary>Cuántos sockets TCP y UDP (IPv4 e IPv6) tiene abiertos un proceso.</summary>
    public static int CountSockets(int processId)
    {
        const int AF_INET = 2, AF_INET6 = 23;
        return Count(tcp: true, AF_INET, rowSize: 24, pidOffset: 20) + Count(tcp: true, AF_INET6, rowSize: 56, pidOffset: 52)
             + Count(tcp: false, AF_INET, rowSize: 12, pidOffset: 8) + Count(tcp: false, AF_INET6, rowSize: 28, pidOffset: 24);

        int Count(bool tcp, int family, int rowSize, int pidOffset)
        {
            // Todas las conexiones con su proceso: TCP_TABLE_OWNER_PID_ALL (5) y UDP_TABLE_OWNER_PID (1).
            uint Query(byte* buffer, ref int bytes) => tcp
                ? GetExtendedTcpTable(buffer, ref bytes, false, family, 5, 0)
                : GetExtendedUdpTable(buffer, ref bytes, false, family, 1, 0);

            int size = 0;
            Query(null, ref size);
            size += 64 * rowSize; // por si se abren conexiones entre las dos llamadas
            var table = new byte[size];
            fixed (byte* p = table)
            {
                var error = Query(p, ref size);
                if (error != 0) throw new System.ComponentModel.Win32Exception((int)error);
                int count = 0, rows = *(int*)p;
                for (int i = 0; i < rows; i++)
                {
                    if (*(int*)(p + 4 + i * rowSize + pidOffset) == processId) count++;
                }
                return count;
            }
        }
    }
}

namespace SnapTools.Interop;

public static unsafe class ProcessMemory
{
    /// <summary>Memoria privada y working set del proceso actual, en MB.</summary>
    public static (double PrivateMb, double WorkingSetMb) GetCurrent()
    {
        var c = new PROCESS_MEMORY_COUNTERS_EX { cb = (uint)sizeof(PROCESS_MEMORY_COUNTERS_EX) };
        Psapi.GetProcessMemoryInfo(Kernel32.GetCurrentProcess(), &c, c.cb);
        return (c.PrivateUsage / 1048576.0, c.WorkingSetSize / 1048576.0);
    }

    /// <summary>Devuelve al sistema las páginas no usadas (tras cerrar el editor).</summary>
    public static void TrimWorkingSet() => Kernel32.SetProcessWorkingSetSize(Kernel32.GetCurrentProcess(), -1, -1);
}

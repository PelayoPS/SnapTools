using System.Runtime.InteropServices;

// Todas estas DLL son de Windows: se cargan solo de System32, nunca de la carpeta del programa ni de la actual.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

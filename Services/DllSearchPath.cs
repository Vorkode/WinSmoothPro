using System.Runtime.InteropServices;

// Load Windows libraries only from System32, so a DLL placed next to the program is never picked up.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

using System.Runtime.InteropServices;

// Every DllImport in the app assembly (all Windows system DLLs) loads from System32 only, never from the folder the program was started in, so a planted
// DLL next to a portable copy (in Downloads, say) can't be picked up when it runs as administrator (audit 2026-12-24).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

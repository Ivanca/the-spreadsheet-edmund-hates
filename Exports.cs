// using MewgenicsModSdk;
// using MewgenicsModSdk.Api;
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;


public static class Exports
{
    private static readonly TheSpredsheetEdmundHates _mod = new();

	//? 0 = not started, 1 = initialized (or initialization in progress).
	private static int _initState;

	//? Single guarded entry point for every loader path:
	//?   - "module-initializer": the chainloader (Mewtator manifest or
	//?     ScanPath) loaded this DLL directly with LoadLibrary;
	//?   - "bridge-mjinit": MewjectorBridge.dll called the MjInit
	//?     export from its GameLoader hook (the original path).
	//? Whichever fires first wins, the other becomes a no-op, so the
	//? mod no longer depends on the bridge being loaded at all.
	internal static void TryInitOnce(string source)
	{
		if (Interlocked.CompareExchange(ref _initState, 1, 0) != 0)
		{
			ModLog.Write($"Init already done, ignoring init request from {source}.");
			return;
		}
		try
		{
			ModLog.Write($"Init requested via {source}.");
			if (MewjectorApi.Resolve())
			{
				_mod.MjInit();
				ModLog.Write($"Init via {source} completed.");
			}
			else
			{
				// Allow a later retry through another loader path.
				Interlocked.Exchange(ref _initState, 0);
				ModLog.Write($"Init via {source} aborted: Mewjector API v3 unavailable (see Resolve failure above).");
			}
		}
		catch (Exception ex)
		{
			// Never let initialization fail the DLL load itself.
			Interlocked.Exchange(ref _initState, 0);
			ModLog.Write($"Init via {source} threw {ex.GetType().Name}: {ex.Message}");
		}
	}

    [UnmanagedCallersOnly(EntryPoint = "MjInit")]
    public static void MjInit() => TryInitOnce("bridge-mjinit");

	//? NativeAOT runs module initializers when the library is loaded,
	//? which is exactly the LoadLibrary call the chainloader makes.
	//? This makes the single-DLL (Mewtator dll support) path work
	//? without MewjectorBridge.dll; the bridge path stays as fallback.
	[ModuleInitializer]
	internal static void InitOnLoad() => TryInitOnce("module-initializer");
}

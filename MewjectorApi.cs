using System;
using System.Runtime.InteropServices;
using System.Text;


/// <summary>
/// C# binding for the Mewjector chainloader API (version.dll).
///
/// Mirrors all typedefs in mewjector.h.  Call <see cref="Resolve"/> once
/// during DLL init (DLL_PROCESS_ATTACH) before using anything else.
///
/// Hook chaining: when multiple mods hook the same RVA, Mewjector chains
/// them by priority (lower = called first).  Each hook's trampoline calls
/// the NEXT hook in the chain, not necessarily the original game function.
/// </summary>
internal static unsafe class MewjectorApi
{
    private const int    MJ_API_VERSION = 3;
    private const string MOD_NAME       = "the_spreadsheet_edmund_hates";

    // ── Win32 ────────────────────────────────────────────────────────────────

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    public static extern nint GetModuleHandleA(string? lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    public static extern nint GetProcAddress(nint hModule, string lpProcName);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
	public static extern bool GetModuleHandleExA(uint dwFlags, nint lpModuleName, out nint phModule);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
	public static extern uint GetModuleFileNameA(nint hModule, StringBuilder lpFilename, uint nSize);

    // ── Function pointer fields (resolved at runtime from version.dll) ───────
    //
    // Each field maps 1-to-1 to a typedef in mewjector.h.

    // int __cdecl (UINT_PTR rva, int stolenBytes, void* hookFn,
    //              void** outTrampoline, int priority, const char* owner)
    private static delegate* unmanaged[Cdecl]<nuint, int, void*, void**, int, byte*, int> _installHook;

    // int __cdecl (UINT_PTR rva)
    private static delegate* unmanaged[Cdecl]<nuint, int> _queryHook;

    // UINT_PTR __cdecl (const char* owner)
    private static delegate* unmanaged[Cdecl]<byte*, nuint> _allocTypeIdPair;

    // int __cdecl (const char* category, const char* name, const char* owner)
    private static delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int> _registerName;

    // const char* __cdecl (const char* category, const char* name)
    private static delegate* unmanaged[Cdecl]<byte*, byte*, byte*> _lookupName;

    // UINT_PTR __cdecl (void)
    private static delegate* unmanaged[Cdecl]<nuint> _getGameBase;

    // void __cdecl (const char* owner, const char* fmt, ...)
    // We call it with no varargs — message is pre-formatted and passed as fmt.
    // cdecl callee-clean convention makes this safe; we just escape any literal %.
    private static delegate* unmanaged[Cdecl]<byte*, byte*, void> _log;

    // int __cdecl (void)
    private static delegate* unmanaged[Cdecl]<int> _verifyHooks;

    // int __cdecl (void)
    private static delegate* unmanaged[Cdecl]<int> _getVersion;

    // ── State ────────────────────────────────────────────────────────────────

    /// <summary>True after a successful <see cref="Resolve"/> call.</summary>
    public static bool IsAvailable { get; private set; }

    /// <summary>Game executable base address, as reported by mewjector.</summary>
    public static nuint GameBase { get; private set; }

    // ── Resolve ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Resolves all Mewjector API functions from the running version.dll.
    /// Returns <c>true</c> if successful.  Safe to call when Mewjector is absent.
    /// Idempotent — subsequent calls return the cached result immediately.
    /// </summary>
    public static bool Resolve()
    {
        if (IsAvailable) return true;

        nint hMJ = GetModuleHandleA("version.dll");

		//? version.dll not loaded at all usually means the chainloader
		//? proxy is missing from the game folder, so no DLL mod can load.
        if (hMJ == 0) {
			ModLog.Write("MewjectorApi.Resolve failed: version.dll module not found. Is Mewjector (version.dll) installed in the Mewgenics folder?");
            return false;
        }


        // Version gate: reject older chainloaders before touching any other export.
        nint fnVer = GetProcAddress(hMJ, "MJ_GetVersion");
        if (fnVer == 0) {
			ModLog.Write("MewjectorApi.Resolve failed: MJ_GetVersion export not found in version.dll. This is not Mewjector API v3 (or not Mewjector at all).");
            return false;
        }
        _getVersion = (delegate* unmanaged[Cdecl]<int>)fnVer;
		int apiVersion = _getVersion();
		ModLog.Write($"MewjectorApi.Resolve: version.dll found, MJ_GetVersion={apiVersion}");
        if (apiVersion < MJ_API_VERSION) {
			ModLog.Write($"MewjectorApi.Resolve failed: chainloader API v{apiVersion} is older than required v{MJ_API_VERSION}. Update Mewjector.");
			return false;
		}

		//? Only MJ_InstallHook and MJ_GetGameBase are required by this
		//? mod. The remaining exports are bound when present so that a
		//? future chainloader dropping an unused export cannot silently
		//? disable the whole mod (that used to happen here).
        if (!Bind(hMJ, "MJ_InstallHook",     out nint p0) ||
            !Bind(hMJ, "MJ_GetGameBase",     out nint p5))
        {
			//? Fall back to the proxy exports re-exported by
			//? MewjectorBridge.dll (same signatures, forwards to MJ).
			nint hBridge = GetModuleHandleA("MewjectorBridge.dll");
			if (hBridge != 0 &&
			    Bind(hBridge, "MJ_InstallHook", out p0) &&
			    Bind(hBridge, "MJ_GetGameBase", out p5))
			{
				ModLog.Write("MewjectorApi.Resolve: MJ_InstallHook/MJ_GetGameBase missing in version.dll, using MewjectorBridge.dll proxies.");
			}
			else
			{
				ModLog.Write("MewjectorApi.Resolve failed: MJ_InstallHook and/or MJ_GetGameBase export missing in version.dll and MewjectorBridge.dll.");
				return false;
			}
        }
        Bind(hMJ, "MJ_QueryHook",       out nint p1);
        Bind(hMJ, "MJ_AllocTypeIdPair", out nint p2);
        Bind(hMJ, "MJ_RegisterName",    out nint p3);
        Bind(hMJ, "MJ_LookupName",      out nint p4);
        Bind(hMJ, "MJ_Log",             out nint p6);
        Bind(hMJ, "MJ_VerifyHooks",     out nint p7);

        _installHook     = (delegate* unmanaged[Cdecl]<nuint, int, void*, void**, int, byte*, int>)p0;
        _queryHook       = (delegate* unmanaged[Cdecl]<nuint, int>)p1;
        _allocTypeIdPair = (delegate* unmanaged[Cdecl]<byte*, nuint>)p2;
        _registerName    = (delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int>)p3;
        _lookupName      = (delegate* unmanaged[Cdecl]<byte*, byte*, byte*>)p4;
        _getGameBase     = (delegate* unmanaged[Cdecl]<nuint>)p5;
        _log             = (delegate* unmanaged[Cdecl]<byte*, byte*, void>)p6;
        _verifyHooks     = (delegate* unmanaged[Cdecl]<int>)p7;

        GameBase    = _getGameBase();
		//? MJ_GetGameBase should never return 0 inside the game; the
		//? main executable handle is the same address if it ever does.
		if (GameBase == 0)
			GameBase = (nuint)GetModuleHandleA(null);
        IsAvailable = true;
		ModLog.Write($"MewjectorApi.Resolve succeeded: GameBase=0x{GameBase:X}, MJ_Log bound={p6 != 0}");
        return true;
    }

    private static bool Bind(nint hMod, string name, out nint fn)
    {
        fn = GetProcAddress(hMod, name);
        return fn != 0;
    }

    // ── Public wrappers ──────────────────────────────────────────────────────

    /// <summary>
    /// Sends a message to the shared Mewjector log.
    /// Any literal <c>%</c> in <paramref name="message"/> is escaped so that
    /// mewjector's internal printf doesn't misinterpret it.
    /// </summary>
    public static void Log(string message)
    {
		//? MJ_Log is optional: ModLog still records the message to the
		//? file log when the chainloader does not export it.
        if (!IsAvailable || (nint)_log == 0) return;
        // Escape % → %% so printf in mewjector treats them as literals.
        string safe = message.IndexOf('%') >= 0 ? message.Replace("%", "%%") : message;
        fixed (byte* pOwner = Utf8Z(MOD_NAME))
        fixed (byte* pMsg   = Utf8Z(safe))
            _log(pOwner, pMsg);
    }

    /// <summary>
    /// Installs a chainable function detour at <paramref name="rva"/> via Mewjector.
    /// Pass <paramref name="stolenBytes"/>=0 (default) to let Mewjector's built-in
    /// LDE auto-detect the stolen byte count from the function prologue.
    /// </summary>
    /// <param name="rva">Target RVA inside the game executable.</param>
    /// <param name="hookFn">
    ///   Pointer to an <c>[UnmanagedCallersOnly]</c> static method whose signature
    ///   matches the target function.
    /// </param>
    /// <param name="priority">
    ///   Hook priority — lower value fires first in the chain (default 10).
    /// </param>
    /// <param name="stolenBytes">
    ///   Override the stolen byte count.  0 = auto-detect via LDE.
    /// </param>
    /// <returns>
    ///   Trampoline pointer to cast and call as the original function,
    ///   or zero if the installation failed.
    /// </returns>
    public static unsafe delegate* unmanaged<long, long, nint, nint, nint> InstallHook(long rva, void* hookFn, int priority = 10, int stolenBytes = 0)
    {
        if (!IsAvailable)
            throw new InvalidOperationException("MewjectorApi.Resolve() has not been called or failed");
        void* trampoline = null;
        fixed (byte* pOwner = Utf8Z(MOD_NAME))
        {
			int result = _installHook((nuint)rva, stolenBytes, hookFn, &trampoline, priority, pOwner);
			//? A null trampoline means this hook is NOT installed. The
			//? caller stores it and would later call through null (or
			//? silently lose the feature), so always leave a trace.
			if (result == 0 || trampoline == null)
				ModLog.Write($"MJ_InstallHook failed: RVA=0x{rva:X} priority={priority} result={result} trampoline={(nint)trampoline:X}");
		}
        return (delegate* unmanaged<long, long, nint, nint, nint>)trampoline;
    }

	//? Directory containing the_spreadsheet_edmund_hates.dll itself,
	//? resolved from the address of one of its own exported functions.
	//? Lets the mod find its folder (SWF assets, log file) without
	//? depending on MewjectorBridge.dll being loaded.
	public static unsafe string? GetOwnModuleDirectory()
	{
		const uint GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS = 0x00000004;
		nint hModule = 0;
		//? &Exports.MjInit is inside this DLL, same trick as the bridge.
		delegate* unmanaged<void> ownFn = &Exports.MjInit;
		if (!GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, (nint)ownFn, out hModule) || hModule == 0)
			hModule = GetModuleHandleA("the_spreadsheet_edmund_hates.dll");
		if (hModule == 0)
			return null;
		var buffer = new StringBuilder(1024);
		uint length = GetModuleFileNameA(hModule, buffer, (uint)buffer.Capacity);
		if (length == 0 || length >= (uint)buffer.Capacity)
			return null;
		string fullPath = buffer.ToString();
		int slash = fullPath.LastIndexOf('\\');
		return slash > 0 ? fullPath[..slash] : null;
	}

    /// <returns>1 if any mod has hooked <paramref name="rva"/>, 0 otherwise.</returns>
    public static int QueryHook(long rva) => IsAvailable ? _queryHook((nuint)rva) : 0;

    /// <returns>Pass count from Mewjector's trampoline integrity check.</returns>
    public static int VerifyHooks() => IsAvailable ? _verifyHooks() : 0;

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static byte[] Utf8Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
}

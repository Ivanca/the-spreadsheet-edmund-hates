// using MewgenicsModSdk;
// using MewgenicsModSdk.Game;
using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;


public partial class TheSpredsheetEdmundHates
{

    unsafe static delegate* unmanaged<nint, nint, nint, nint> _hookProcessCmds;
    static DateTime dateInstalled = DateTime.Now;

    internal unsafe void Autoinjector()
    {
        _hookProcessCmds = (delegate* unmanaged<nint, nint, nint, nint>)(void*)MewjectorApi.InstallHook(
            0x9b8bb0, (void*)(delegate* unmanaged<nint, nint, nint, nint>)&HookProcessCmds);
    }
    
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetModuleFileName(
        IntPtr hModule,
        StringBuilder lpFilename,
        int nSize);

    [UnmanagedCallersOnly]
    private static unsafe nint HookProcessCmds(
    nint application,
    nint argc,
    nint argv)
    {
        string[] args = ReadArgv(argv, argc);

        bool hasModPaths = false;

        foreach (string arg in args)
        {
            if (string.Equals(arg, "-modpaths",
                StringComparison.OrdinalIgnoreCase))
            {
                hasModPaths = true;
                break;
            }
        }

        string[] newArgs;
        var buffer = new StringBuilder(32768);
		//? Prefer the bridge directory when the bridge is loaded (original behaviour).
		//? Calling through a null function pointer when it is not loaded used to crash here, and the bridge-less (single DLL) load path needs the fallback:
		//? this DLL lives in the same mod folder as the bridge did.
        string? dllDirectory = null;
        nint bridge = MewjectorApi.GetModuleHandleA("the_spreadsheet_edmund_hates_MewjectorBridge.dll");
		if (bridge != 0)
		{
			nint fnGetBridgeDirectory = MewjectorApi.GetProcAddress(bridge, "GetBridgeDirectory");
			if (fnGetBridgeDirectory != 0)
			{
				var fnGetBridgeDirectoryDelegate = (delegate* unmanaged[Cdecl]<nint>)(void*)fnGetBridgeDirectory;
				dllDirectory = Marshal.PtrToStringAnsi(fnGetBridgeDirectoryDelegate());
			}
		}
		if (string.IsNullOrEmpty(dllDirectory))
			dllDirectory = MewjectorApi.GetOwnModuleDirectory();

        if (string.IsNullOrEmpty(dllDirectory))
        {
			ModLog.Write("[HOOK] HookProcessCmds: could not determine mod folder (bridge not loaded and own-directory lookup failed), SWF assets will not be auto-added.");
            return _hookProcessCmds(application, argc, argv);
        }

        string ModPath = dllDirectory!;

        // get the dateCreated time of the dll file
        string dllPath = Path.Combine(ModPath, "the_spreadsheet_edmund_hates.dll");
        dateInstalled = File.GetCreationTime(dllPath);
        ModLog.Write($"[HOOK] HookProcessCmds: ModPath={ModPath} hasModPaths={hasModPaths} args={string.Join(" ", args)} dateInstalled={dateInstalled:yyyy-MM-dd HH:mm:ss} ");
        // dateInstalled = DateTime.Now.AddDays(-94); // for testing purposes, set the dateInstalled

        if (hasModPaths)
        {
            // check if "the_spreadsheet_edmund_hates" is already present in the -modpaths
            bool hasCatStable = false;
            foreach (string arg in args)
            {
                if (arg.Contains("the_spreadsheet_edmund_hates"))
                {
                    hasCatStable = true;
                    break;
                }
            }
            if (!hasCatStable)
            {
                return _hookProcessCmds(application, argc, argv);
            }
            // Existing -modpaths handling accepts additional paths.
            newArgs = new string[args.Length + 1];

            Array.Copy(args, newArgs, args.Length);

            newArgs[^1] = ModPath;
        }
        else
        {
			//? argv[0] is the executable path; without it there is nothing sane to splice the arguments into.
			if (args.Length == 0)
			{
				ModLog.Write("[HOOK] HookProcessCmds: empty argv, calling original unchanged.");
				return _hookProcessCmds(application, argc, argv);
			}
            // Insert -modpaths + our path immediately after argv[0].
            newArgs = new string[args.Length + 2];

            newArgs[0] = args[0];
            newArgs[1] = "-modpaths";
            newArgs[2] = ModPath;

            Array.Copy(
                args,
                1,
                newArgs,
                3,
                args.Length - 1);
        }

        IntPtr newArgv = AllocateArgv(newArgs);

        try
        {
            ModLog.Write($"[HOOK] HookProcessCmds: Calling _hookProcessCmds with newArgs={string.Join(" ", newArgs)}");
            _hookProcessCmds(
                application,
                newArgs.Length,
                newArgv);
        }
        finally
        {
            FreeArgv(newArgv, newArgs.Length);
        }
        return 0;
    }


    private static string[] ReadArgv(nint argv, nint argc)
    {
        string[] result = new string[argc];

        for (int i = 0; i < argc; i++)
        {
            IntPtr p = Marshal.ReadIntPtr(
                argv,
                i * IntPtr.Size);

            result[i] = Marshal.PtrToStringAnsi(p) ?? "";
        }

        return result;
    }

    private static IntPtr AllocateArgv(string[] args)
    {
        IntPtr argv = Marshal.AllocHGlobal(
            args.Length * IntPtr.Size);

        for (int i = 0; i < args.Length; i++)
        {
            IntPtr str = Marshal.StringToHGlobalAnsi(args[i]);

            Marshal.WriteIntPtr(
                argv,
                i * IntPtr.Size,
                str);
        }

        return argv;
    }

    private static void FreeArgv(IntPtr argv, int argc)
    {
        for (int i = 0; i < argc; i++)
        {
            IntPtr str = Marshal.ReadIntPtr(
                argv,
                i * IntPtr.Size);

            Marshal.FreeHGlobal(str);
        }

        Marshal.FreeHGlobal(argv);
    }


}
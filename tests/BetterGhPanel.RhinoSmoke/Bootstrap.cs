using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

// The executable also references Core. Bind the requested payload before the host
// type is loaded or any of its Core-using methods are compiled.
internal static class Bootstrap
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool treeOnly = args.Length is 1 or 2 && args[0] == "--tree-only";
        if (!treeOnly && !(args.Length is 2 or 3 && args[0] == "--fixture"))
        {
            Console.Error.WriteLine("Usage: --tree-only [plugin path] or --fixture <fixture> [plugin path]. Use run.ps1 for all fixtures.");
            return 2;
        }
        try
        {
            int pathIndex = treeOnly ? 1 : 2;
            string plugin = Path.GetFullPath(args.Length > pathIndex ? args[pathIndex] : "src/BetterGhPanel/bin/Release/net7.0/BetterGhPanel.gha");
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(plugin)!, "BetterGhPanel.Core.dll"));
            return RunHost(treeOnly ? null : args[1], plugin);
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunHost(string? fixture, string plugin) => Program.Run(fixture, plugin);
}

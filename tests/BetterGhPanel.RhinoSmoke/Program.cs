using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using BetterGhPanel.Core;
using Grasshopper.Kernel;
using Rhino.Runtime.InProcess;

internal static class Program
{
    private static string _system = string.Empty;
    private static string _grasshopper = string.Empty;
    private static string _plugin = string.Empty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Dictionary<string, Func<Assembly, Task>> Fixtures() => new(StringComparer.Ordinal)
    {
        ["capture-safety"] = assembly => { FixtureUserData.EnsureRegistered(); CaptureSafetyChecks.VerifyManaged(assembly); CaptureSafetyChecks.VerifyNativeCapabilities(assembly); CaptureSafetyChecks.VerifyNativeUserData(assembly); return Task.CompletedTask; },
        ["preview-safety"] = PreviewSafetyChecks.Run,
        ["standalone-compatibility"] = assembly => { FixtureUserData.EnsureRegistered(); return StandaloneCompatibilityChecks.Run(assembly); },
    };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetDllDirectory(string path);

    // Runs one fixture in a windowless Rhino, or the managed checks alone when fixture is null.
    internal static int Run(string? fixture, string plugin)
    {
        _plugin = plugin;
        _system = Environment.GetEnvironmentVariable("RHINO_SYSTEM_PATH") ?? "C:/Program Files/Rhino 8/System";
        _grasshopper = Path.GetFullPath(Path.Combine(_system, "../Plug-ins/Grasshopper"));
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Environment.SetEnvironmentVariable("PATH", _system + ";" + Environment.GetEnvironmentVariable("PATH"));
        SetDllDirectory(_system);

        var assembly = Assembly.LoadFrom(plugin);
        foreach (var loaded in new[] { assembly, LoadedCore() })
        {
            // A stale copy of either file would silently test the wrong build.
            if (!string.Equals(Path.GetDirectoryName(loaded.Location), Path.GetDirectoryName(plugin), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Not loaded from the requested build: " + loaded.Location);
            Console.WriteLine("Testing " + loaded.Location + " SHA-256 " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(loaded.Location))).ToLowerInvariant());
        }
        if (fixture == null)
        {
            CaptureSafetyChecks.VerifyManaged(assembly);
            NativeGroupFixture.VerifyCycles(assembly);
            Console.WriteLine("PASS: Managed capture safety checks completed (Rhino host not started).");
            return 0;
        }
        return RunHost(fixture, Fixtures()[fixture], assembly);
    }

    private static Assembly? Resolve(object? sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name + ".dll";
        foreach (string directory in new[] { _system, _grasshopper, Path.GetDirectoryName(_plugin)! })
        {
            string path = Path.Combine(directory, name);
            if (File.Exists(path)) return Assembly.LoadFrom(path);
        }
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunHost(string name, Func<Assembly, Task> fixture, Assembly assembly)
    {
        Console.WriteLine("Starting Rhino without a window; no plugin installation will be performed.");
        // Hidden and normal windows wait behind Rhino's licence notice when it has one to show.
        using var host = new RhinoCore(new[] { "/nosplash", "/notemplate" }, WindowStyle.NoWindow);
        Console.WriteLine("Rhino initialized: " + Rhino.RhinoApp.Version);
        using var eto = new Eto.Forms.Application(new Eto.Wpf.Platform());
        var pluginId = Rhino.PlugIns.PlugIn.IdFromName("Grasshopper");
        SmokeAssertions.Check(pluginId != Guid.Empty && Rhino.PlugIns.PlugIn.LoadPlugIn(pluginId, true, true), "Installed Grasshopper host plug-in starts before UI rendering");
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Forms.WindowsFormsSynchronizationContext());
        UiThread.Redirect();
        // A windowless Rhino never raises its Idle event, even through RhinoCore.RaiseIdle.
        // Call the managed handler Rhino itself calls; the plugin frees preview memory there.
        var idle = typeof(Rhino.RhinoApp).GetMethod("OnIdle", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("Rhino.RhinoApp.OnIdle");
        System.Windows.Forms.Application.Idle += (sender, args) => { host.DoIdle(); idle.Invoke(null, new object[] { 0 }); };
        int exitCode = 1;
        using var context = new System.Windows.Forms.ApplicationContext();
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += async (sender, args) =>
        {
            timer.Stop();
            try
            {
                var rhino = Rhino.RhinoDoc.ActiveDoc ?? Rhino.RhinoDoc.Create(null);
                rhino.Views.ActiveView ??= rhino.Views.Add("Panel fixture", Rhino.Display.DefinedViewportProjection.Perspective,
                    new Rectangle(0, 0, 640, 480), false);
                GH_Document.EnableSolutions = true;
                await UiThread.Verify();
                PreviewLimits.UseLegacy(assembly);
                await fixture(assembly);
                // run.ps1 needs this line as well as exit code 0, so an early native exit cannot pass.
                Console.WriteLine($"PASSED {name}: {SmokeAssertions.Count} checks");
                exitCode = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { context.ExitThread(); }
        };
        timer.Start();
        System.Windows.Forms.Application.Run(context);
        return exitCode;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Assembly LoadedCore() => typeof(PanelSnapshot).Assembly;
}

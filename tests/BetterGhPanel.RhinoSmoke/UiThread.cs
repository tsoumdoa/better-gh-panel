using System;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Rhino;

// Without a main window, RhinoApp.InvokeOnUiThread runs its callback on the calling
// thread. The plugin's callbacks then race with Grasshopper's solver, which cannot
// happen in a normal Rhino. Send them to the main thread, as Rhino does.
internal static class UiThread
{
    private static int _thread;
    private static SynchronizationContext? _context;

    // Call on the main thread, after its synchronization context is set.
    internal static void Redirect()
    {
        _thread = Environment.CurrentManagedThreadId;
        _context = SynchronizationContext.Current;
        new Harmony("panel-plus-test-host").Patch(AccessTools.Method(typeof(RhinoApp), nameof(RhinoApp.InvokeOnUiThread)),
            prefix: new HarmonyMethod(typeof(UiThread), nameof(Post)));
    }

    private static bool Post(Delegate method, object[] args)
    {
        if (Environment.CurrentManagedThreadId == _thread) return true;
        _context!.Post(_ => method.DynamicInvoke(args), null);
        return false;
    }

    internal static async Task Verify()
    {
        var thread = new TaskCompletionSource<int>();
        await Task.Run(() => RhinoApp.InvokeOnUiThread(() => thread.SetResult(Environment.CurrentManagedThreadId)));
        if (await thread.Task != _thread) throw new InvalidOperationException("RhinoApp.InvokeOnUiThread does not reach the main thread.");
    }
}

using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.GUI.Widgets;

// Grasshopper's canvas and editor are WinForms controls on Windows and Mac.
#pragma warning disable CA1416
namespace BetterGhPanel.UI
{
    internal interface IPanelInputTarget
    {
        bool OwnsCanvas(GH_Canvas canvas);
        bool ContainsCanvasPoint(PointF point);
        bool HandleWheel(GH_Canvas canvas, PointF point, int delta);
        bool HandleKey(GH_Canvas canvas, Keys keyData);
        void FocusReleased();
    }

    // Grasshopper always zooms on the wheel and routes keys to canvas navigation,
    // menu shortcuts and the Rhino command line. Panel+ claims the wheel and a few
    // keys only while one panel is explicitly focused (clicked into, drawn with a
    // focus ring). Everything else, and every gesture with that panel unfocused,
    // reaches Grasshopper's own handlers unchanged. A click elsewhere or Esc
    // releases focus, and so does a HopperDraw tool started while it is held.
    // A widget drawn over the panel keeps the clicks and wheel it covers. If the
    // host handlers cannot be located safely, Panel+ leaves them untouched and
    // these conveniences are simply unavailable.
    internal static class PanelCanvasInput
    {
        private static WeakReference<IPanelInputTarget>? _focused;
        private static readonly ConditionalWeakTable<GH_Canvas, object> HookedCanvases = new ConditionalWeakTable<GH_Canvas, object>();
        private static WeakReference<Control>? _hookedEditor;

        // Hopper plugins' shared query: does the canvas have an active HopperDraw tool?
        private static readonly int DrawingActive = Environment.OSVersion.Platform == PlatformID.Win32NT
            ? RegisterWindowMessage("Hopper.Grasshopper.CanvasShortcut.DrawingActive.v1") : 0;
        // The last click into the panel was made with a drawing tool already active.
        private static bool _focusedWhileDrawing;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        // While true, Panel+'s own widgets contain nothing. Widgets that yield to any
        // other widget, as Conduit+ cards do, then answer for themselves.
        internal static bool FindingWidget { get; private set; }

        // The widget drawn over a point, other than Panel+'s own input widgets.
        internal static IGH_Widget? WidgetAt(GH_Canvas canvas, Point control)
        {
            var point = canvas.Viewport.UnprojectPoint(control);
            FindingWidget = true;
            try { return canvas.Widgets.LastOrDefault(widget => widget.Visible && widget.Contains(control, point)); }
            catch (Exception) { return null; }
            finally { FindingWidget = false; }
        }

        internal static void Focus(IPanelInputTarget target, GH_Canvas canvas)
        {
            if (TryGetFocused(out var current) && !ReferenceEquals(current, target))
            {
                _focused = null;
                current.FocusReleased();
            }
            _focused = new WeakReference<IPanelInputTarget>(target);
            _focusedWhileDrawing = IsDrawing(canvas);
            HookCanvas(canvas);
            HookEditor();
        }

        internal static bool IsFocused(IPanelInputTarget target) => TryGetFocused(out var current) && ReferenceEquals(current, target);

        internal static void Release(IPanelInputTarget target)
        {
            if (!IsFocused(target)) return;
            _focused = null;
            target.FocusReleased();
        }

        private static bool TryGetFocused(out IPanelInputTarget target)
        {
            target = null!;
            return _focused != null && _focused.TryGetTarget(out target!) && target != null;
        }

        private static void ReleaseCurrent()
        {
            if (!TryGetFocused(out var current)) return;
            _focused = null;
            current.FocusReleased();
        }

        private static void HookCanvas(GH_Canvas canvas)
        {
            if (HookedCanvases.TryGetValue(canvas, out _)) return;
            HookedCanvases.Add(canvas, new object());
            canvas.MouseDown += CanvasMouseDown;
            canvas.DocumentChanged += (_, __) => ReleaseCurrent();
            canvas.Disposed += (_, __) => ReleaseCurrent();
            try
            {
                var method = typeof(GH_Canvas).GetMethod("Canvas_MouseWheel", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new[] { typeof(object), typeof(MouseEventArgs) }, null);
                if (method == null) return;
                var original = (MouseEventHandler?)Delegate.CreateDelegate(typeof(MouseEventHandler), canvas, method, false);
                if (original == null || !Reroute(canvas, "MouseWheel", original)) return;
                canvas.MouseWheel += (sender, e) =>
                {
                    bool handled = false;
                    try { handled = RouteWheel(canvas, e); }
                    catch (Exception) { handled = false; }
                    if (!handled) original(sender, e);
                };
            }
            catch (Exception) { }
        }

        private static void HookEditor()
        {
            var editor = Instances.DocumentEditor;
            if (editor == null || _hookedEditor != null && _hookedEditor.TryGetTarget(out var hooked) && ReferenceEquals(hooked, editor)) return;
            try
            {
                var method = editor.GetType().GetMethod("EditorKeyDown", BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new[] { typeof(object), typeof(KeyEventArgs) }, null);
                if (method == null) return;
                var original = (KeyEventHandler?)Delegate.CreateDelegate(typeof(KeyEventHandler), editor, method, false);
                if (original == null || !Reroute(editor, "KeyDown", original)) return;
                _hookedEditor = new WeakReference<Control>(editor);
                editor.KeyDown += (sender, e) =>
                {
                    bool handled = false;
                    try { handled = RouteKey(e); }
                    catch (Exception) { handled = false; }
                    if (handled)
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        return;
                    }
                    original(sender, e);
                };
            }
            catch (Exception) { }
        }

        // Remove the host's own handler only when its presence and removal can be
        // verified, so the replacement can never run beside it.
        private static bool Reroute(Control control, string eventName, Delegate original)
        {
            if (!Subscribed(control, eventName, original, out bool before) || !before) return false;
            var info = typeof(Control).GetEvent(eventName);
            if (info == null) return false;
            info.RemoveEventHandler(control, original);
            if (Subscribed(control, eventName, original, out bool after) && !after) return true;
            info.AddEventHandler(control, original);
            return false;
        }

        private static bool Subscribed(Control control, string eventName, Delegate handler, out bool subscribed)
        {
            subscribed = false;
            var events = typeof(Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(control) as EventHandlerList;
            // .NET Framework and .NET name the event keys differently.
            var key = (typeof(Control).GetField("Event" + eventName, BindingFlags.Static | BindingFlags.NonPublic) ??
                typeof(Control).GetField("s_" + char.ToLowerInvariant(eventName[0]) + eventName.Substring(1) + "Event", BindingFlags.Static | BindingFlags.NonPublic))?.GetValue(null);
            if (events == null || key == null) return false;
            subscribed = events[key]?.GetInvocationList().Contains(handler) == true;
            return true;
        }

        private static void CanvasMouseDown(object? sender, MouseEventArgs e)
        {
            if (sender is not GH_Canvas canvas || !TryGetFocused(out var target)) return;
            if (!target.OwnsCanvas(canvas) || !target.ContainsCanvasPoint(canvas.Viewport.UnprojectPoint(e.Location)) ||
                WidgetAt(canvas, e.Location) != null) ReleaseCurrent();
            else _focusedWhileDrawing = IsDrawing(canvas);
        }

        private static bool IsDrawing(GH_Canvas canvas) => DrawingActive != 0 && canvas.IsHandleCreated &&
            SendMessage(canvas.Handle, DrawingActive, IntPtr.Zero, IntPtr.Zero) == new IntPtr(1);

        // Drawing starts from the keyboard, so no click has released the panel. It
        // keeps focus only when clicked into after the tool was chosen.
        private static bool ReleasedToDrawing(GH_Canvas canvas)
        {
            if (!IsDrawing(canvas)) { _focusedWhileDrawing = false; return false; }
            if (_focusedWhileDrawing) return false;
            ReleaseCurrent();
            return true;
        }

        private static bool RouteWheel(GH_Canvas canvas, MouseEventArgs e)
        {
            // Modifier + wheel always reaches Grasshopper, so zooming stays one key away.
            if (Control.ModifierKeys != Keys.None && Control.ModifierKeys != Keys.Shift || !TryGetFocused(out var target)) return false;
            if (!target.OwnsCanvas(canvas)) { ReleaseCurrent(); return false; }
            if (canvas.ActiveInteraction != null || ReleasedToDrawing(canvas)) return false;
            // Grasshopper ignores the wheel over the canvas's child controls.
            if (canvas.GetChildAtPoint(e.Location, GetChildAtPointSkip.Invisible) != null || WidgetAt(canvas, e.Location) != null) return false;
            return target.HandleWheel(canvas, canvas.Viewport.UnprojectPoint(e.Location), e.Delta);
        }

        private static bool RouteKey(KeyEventArgs e)
        {
            if (!TryGetFocused(out var target)) return false;
            var canvas = Instances.ActiveCanvas;
            if (canvas == null) return false;
            if (!target.OwnsCanvas(canvas)) { ReleaseCurrent(); return false; }
            // A text box (including Panel+'s own editors) keeps every key it receives.
            if (!canvas.Focused || canvas.ActiveInteraction != null || ReleasedToDrawing(canvas)) return false;
            return target.HandleKey(canvas, e.KeyData);
        }
    }
}
#pragma warning restore CA1416

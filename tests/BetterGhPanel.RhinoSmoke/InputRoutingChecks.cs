using static SmokeAssertions;
using static PanelTestAdapter;
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.GUI.Widgets;
using Grasshopper.Kernel.Types;

// Window messages through Grasshopper's own canvas and editor, shared with stand-ins
// for the plugins that hook the same canvas. Panel+ reroutes two private host handlers,
// so this also shows whether an installed Rhino still has them.
internal static class InputRoutingChecks
{
    private const int LeftDown = 0x201, LeftUp = 0x202, LeftDouble = 0x203, RightDown = 0x204, RightUp = 0x205, WheelMessage = 0x20A, KeyDownMessage = 0x100;

    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);

    internal static async Task Run(Assembly assembly)
    {
        var previous = Instances.DocumentEditor;
        using var editor = new GH_DocumentEditor { StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Opacity = 0 };
        var setEditor = typeof(Instances).GetMethod("SetDocumentEditor", AnyStatic)!;
        setEditor.Invoke(null, new object?[] { editor });
        try
        {
            editor.Bounds = new Rectangle(-20000, -20000, 1200, 900);
            ShowWindow(editor.Handle, 4); // Shown without activation, so the user's window keeps the keyboard.
            using var fixture = await PanelFixture.Solve(assembly, Enumerable.Range(0, 60).Select(i => (IGH_Goo)new GH_Number(i)).ToArray());
            var input = new Input(assembly, Instances.ActiveCanvas, fixture);
            input.HostHandlers();
            input.WidgetOverPanel();
            await input.WidgetWhileMenuOpen();
            input.DrawingTool();
        }
        finally { setEditor.Invoke(null, new object?[] { previous }); }
    }

    private sealed class Input
    {
        private readonly GH_Canvas _canvas;
        private readonly PanelFixture _fixture;
        private readonly object _panel;
        private readonly Type _routing;

        internal Input(Assembly assembly, GH_Canvas canvas, PanelFixture fixture)
        {
            _canvas = canvas; _fixture = fixture; _panel = fixture.Component.Attributes;
            _routing = assembly.GetType("BetterGhPanel.UI.PanelCanvasInput", true)!;
            canvas.Dock = DockStyle.None; // A hidden editor lays its canvas out too small to click below the header.
            canvas.Size = new Size(1100, 800);
            canvas.Document = fixture.Document;
            View();
            SetFocus(canvas.Handle);
            Check(canvas.Focused && ReferenceEquals(Instances.ActiveCanvas, canvas), "The canvas has the keyboard");
        }

        private bool PanelFocused => PropertyValue<bool>(_panel, "KeyboardFocused");
        private int Offset => FieldValue<int>(_panel, "_offset");
        private int Selected => PropertyValue<int>(PropertyValue<object>(_fixture.Component, "RowSelection"), "Count");
        private bool MenuOpen => PropertyValue<bool>(_panel, "MenusOpen");
        private RectangleF Rows => FieldValue<RectangleF>(_panel, "_list");
        private RectangleF Control(string name) => FieldValue<RectangleF>(FieldValue<object>(_panel, "_layout"), name);
        private static PointF Middle(RectangleF bounds) => new PointF(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);

        private void View()
        {
            _canvas.Viewport.Zoom = 1;
            _canvas.Viewport.Target = new Point(0, 0);
            _canvas.Viewport.ComputeProjection();
            Paint();
        }

        // Rows and menu items accept clicks only where they have been painted.
        private void Paint()
        {
            using var bitmap = new Bitmap(_canvas.Width, _canvas.Height);
            for (int i = 0; i < 2; i++) _canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, _canvas.Size));
        }

        private static IntPtr Pack(Point point) => new IntPtr(point.Y << 16 | point.X & 0xffff);
        private Point Client(PointF point) => Point.Round(_canvas.Viewport.ProjectPoint(point));
        private void Click(PointF point, bool right = false)
        {
            var at = Pack(Client(point));
            SendMessage(_canvas.Handle, right ? RightDown : LeftDown, new IntPtr(right ? 2 : 1), at);
            SendMessage(_canvas.Handle, right ? RightUp : LeftUp, IntPtr.Zero, at);
            Paint();
        }
        private void Wheel(PointF point) => SendMessage(_canvas.Handle, WheelMessage, new IntPtr(-120 << 16), Pack(_canvas.PointToScreen(Client(point))));
        private void Key(Keys key) => SendMessage(_canvas.Handle, KeyDownMessage, new IntPtr((int)key), IntPtr.Zero);

        // The zoom after one wheel notch, restoring the view.
        private float ZoomAfterWheel(PointF point)
        {
            Wheel(point);
            float zoom = _canvas.Viewport.Zoom;
            View();
            return zoom;
        }

        internal void HostHandlers()
        {
            var row = new PointF(Rows.X + 60, Rows.Y + 30);
            float native = ZoomAfterWheel(row);
            Check(native != 1 && Offset == 0, "The wheel zooms over a panel without focus");
            Click(row);
            Check(PanelFocused && Selected == 1, "Clicking a row focuses the panel and selects the row");
            Check(ZoomAfterWheel(row) == 1 && Offset > 0, "The wheel scrolls the focused panel instead of zooming");
            Check(ZoomAfterWheel(new PointF(Rows.X + 60, Control("Panel").Bottom + 40)) == native, "Outside the panel the wheel still zooms exactly once");
            int offset = Offset;
            Key(Keys.PageDown);
            Check(Offset > offset, "The focused panel receives keys before the editor");
            Key(Keys.Escape); Key(Keys.Escape);
            Check(!PanelFocused, "Esc clears the selection, then releases focus");
            offset = Offset;
            Key(Keys.PageDown);
            Check(Offset == offset, "A released panel ignores keys");

            // Another plugin may have replaced the host handler first. Panel+ must then add nothing.
            using var other = new GH_Canvas();
            _ = other.Handle;
            var host = (MouseEventHandler)Delegate.CreateDelegate(typeof(MouseEventHandler), other,
                typeof(GH_Canvas).GetMethod("Canvas_MouseWheel", AnyInstance)!);
            int calls = 0;
            other.MouseWheel -= host;
            other.MouseWheel += (_, _) => calls++;
            _routing.GetMethod("HookCanvas", AnyStatic)!.Invoke(null, new object[] { other });
            float before = other.Viewport.Zoom;
            SendMessage(other.Handle, WheelMessage, new IntPtr(120 << 16), IntPtr.Zero);
            Check(calls == 1 && other.Viewport.Zoom == before, "A host handler another plugin replaced is not run again");
        }

        internal void WidgetOverPanel()
        {
            var row = new PointF(Rows.X + 60, Rows.Y + 30);
            Click(row);
            var card = new Card(_canvas, new Rectangle(Client(row).X - 20, Client(row).Y - 10, 40, 20));
            int offset = Offset;
            Check(ZoomAfterWheel(row) != 1 && Offset == offset, "The wheel over a card does not scroll the panel beneath it");
            Click(row);
            Check(card.Clicks == 1 && !PanelFocused, "Clicking a card releases the panel beneath it");
            Click(row, right: true);
            Check(card.Clicks == 2 && !PanelFocused && !MenuOpen, "Right-clicking a card opens no row menu beneath it");

            void SecondClick()
            {
                var at = Pack(Client(row));
                SendMessage(_canvas.Handle, LeftDouble, new IntPtr(1), at);
                SendMessage(_canvas.Handle, LeftUp, IntPtr.Zero, at);
            }

            // A widget can contain the pointer but decline a modified click.
            // Simulate that reply without changing the user's keyboard state.
            card.Decline = true;
            Click(Middle(Control("Sort")));
            Check(MenuOpen, "A menu is open before the declined click");
            Click(row);
            Check(!PanelFocused && !MenuOpen && Selected == 1, "A declined card click dismisses the menu without reaching the row");
            SecondClick();
            Check(!PanelFocused && !MenuOpen && Selected == 1, "A declined card double-click leaves the panel alone");

            card.Decline = false;
            Click(Middle(Control("Sort")));
            Click(row);
            SecondClick();
            Check(card.DoubleClicks == 1 && !PanelFocused && !MenuOpen, "The card still receives its own double-click");

            card.Decline = true;
            Click(Middle(Control("Sort")));
            Check(MenuOpen, "The menu reopens before removing the card");
            Click(row);
            _canvas.Widgets.Remove(card);
            SecondClick();
            // Grasshopper dispatches the separate double-click only to a widget containing the point.
            Check(_canvas.Widgets.Any(w => w.Name == "Panel+ menu" && w.Contains(Client(row), row)),
                "The menu guard owns the trailing double-click after the card disappears");
            Check(!PanelFocused && !MenuOpen, "Removing the declining card does not spill a double-click onto the panel");
        }

        internal async Task WidgetWhileMenuOpen()
        {
            var source = _fixture.Source.Attributes;
            source.Pivot = new PointF(Control("Panel").Right + 150, 300);
            source.ExpireLayout(); source.PerformLayout();
            var beside = Client(Middle(source.Bounds));
            var card = new Card(_canvas, new Rectangle(beside.X - 60, beside.Y - 30, 120, 60));
            Click(Middle(Control("Sort")));
            Check(MenuOpen, "The sort menu opens");
            Click(Middle(source.Bounds));
            Check(card.Clicks == 1 && !MenuOpen && !PanelFocused && !source.Selected,
                "Clicking a card closes an open menu and reaches the card, not the object beneath it");

            Click(Middle(Control("Sort")));
            var menu = PropertyValue<RectangleF>(FieldValue<object>(_panel, "_menu"), "Bounds");
            var item = new PointF(menu.X + 20, menu.Y + 30);
            card.Area = new Rectangle(Client(item).X - 15, Client(item).Y - 9, 30, 18);
            var sort = PropertyValue<BetterGhPanel.Core.PanelQueryOptions>(_fixture.Session, "Options").SortMode;
            Click(item);
            Check(card.Clicks == 2 && !MenuOpen && PropertyValue<BetterGhPanel.Core.PanelQueryOptions>(_fixture.Session, "Options").SortMode == sort,
                "A menu item hidden by a card is not chosen");
            _canvas.Widgets.Remove(card);
            // Installed plugins may add widgets of their own to this canvas meanwhile.
            await PanelFixture.Wait(() => _canvas.Widgets.All(widget => widget.GetType().Assembly != _routing.Assembly));
            Check(_canvas.ActiveWidget == null, "Closed menus leave no widget behind");
        }

        internal void DrawingTool()
        {
            var row = new PointF(Rows.X + 60, Rows.Y + 30);
            Click(row);
            using var tool = new DrawingPeer(_canvas.Handle);
            Key(Keys.PageDown);
            Check(PanelFocused, "An installed but idle drawing plugin leaves the panel focused");
            int offset = Offset;
            tool.Active = true;
            Key(Keys.PageUp);
            Check(Offset == offset && !PanelFocused, "A drawing tool started from the keyboard takes the keys from the panel");
            tool.Active = false;
            Click(row);
            tool.Active = true;
            Check(PanelFocused && ZoomAfterWheel(row) != 1 && Offset == offset && !PanelFocused, "A drawing tool takes the wheel from the panel");
            tool.Active = false;
            Click(row);
            tool.Active = true;
            Click(new PointF(row.X, row.Y + 40));
            Check(!PanelFocused && Selected == 1, "While drawing, a click still selects a row but releases the panel");
        }
    }

    // Yields to every other widget, as Conduit+'s pinned cards do.
    private sealed class Card : GH_Widget
    {
        private bool _asking;
        internal Rectangle Area;
        internal int Clicks, DoubleClicks;
        internal bool Decline;
        internal Card(GH_Canvas canvas, Rectangle area)
        {
            Owner = canvas; Area = area;
            canvas.Widgets.Insert(0, this); // Conduit+ registers while the canvas is built, so before any Panel+ widget.
        }
        public override bool Visible { get; set; } = true;
        public override string Name => "Card";
        public override string Description => "";
        public override Bitmap Icon_24x24 => null!;
        public override void Render(GH_Canvas canvas) { }
        public override bool Contains(Point control, PointF canvas)
        {
            if (_asking || !Area.Contains(control)) return false;
            _asking = true;
            try { return !Owner.Widgets.Any(widget => widget != this && widget.Visible && widget.Contains(control, canvas)); }
            finally { _asking = false; }
        }
        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (!Contains(e.ControlLocation, e.CanvasLocation)) return GH_ObjectResponse.Ignore;
            if (Decline) return GH_ObjectResponse.Ignore;
            if (e.Clicks > 1) DoubleClicks++;
            Clicks++;
            return GH_ObjectResponse.Handled;
        }
    }

    // Answers the query HopperDraw answers from its own hook on the canvas window.
    private sealed class DrawingPeer : NativeWindow, IDisposable
    {
        private static readonly int Query = RegisterWindowMessage("Hopper.Grasshopper.CanvasShortcut.DrawingActive.v1");
        internal bool Active;
        internal DrawingPeer(IntPtr canvas) => AssignHandle(canvas);
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Query && Active) message.Result = new IntPtr(1);
            else base.WndProc(ref message);
        }
        public void Dispose() => ReleaseHandle();
    }
}

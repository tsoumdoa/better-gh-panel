using System.Collections.Generic;
using System.Drawing;

// Rhino supplies System.Drawing on the Grasshopper canvas.
#pragma warning disable CA1416
namespace BetterGhPanel.UI
{
    // Brushes, pens and derived fonts shared by the rows and cells of one paint
    // pass. Colours already carry the theme and sizes are in canvas units, so a
    // theme or zoom change needs no invalidation. The panel's Render releases
    // them when each pass ends; callers never dispose or modify them.
    internal static class CanvasPaint
    {
        private static readonly Dictionary<Color, SolidBrush> Brushes = new Dictionary<Color, SolidBrush>();
        private static readonly Dictionary<(Color, float), Pen> Pens = new Dictionary<(Color, float), Pen>();
        private static readonly Dictionary<(string, float, FontStyle, GraphicsUnit), Font> Fonts = new Dictionary<(string, float, FontStyle, GraphicsUnit), Font>();

        internal static SolidBrush Brush(Color color)
        {
            if (!Brushes.TryGetValue(color, out var brush)) Brushes[color] = brush = new SolidBrush(color);
            return brush;
        }

        internal static Pen Pen(Color color, float width = 1)
        {
            if (!Pens.TryGetValue((color, width), out var pen)) Pens[(color, width)] = pen = new Pen(color, width);
            return pen;
        }

        internal static Font Font(FontFamily family, float size, FontStyle style, GraphicsUnit unit)
        {
            var key = (family.Name, size, style, unit);
            if (!Fonts.TryGetValue(key, out var font)) Fonts[key] = font = new Font(family, size, style, unit);
            return font;
        }

        internal static Font Font(Font prototype, FontStyle style) => Font(prototype.FontFamily, prototype.Size, style, prototype.Unit);

        internal static void Release()
        {
            foreach (var brush in Brushes.Values) brush.Dispose();
            foreach (var pen in Pens.Values) pen.Dispose();
            foreach (var font in Fonts.Values) font.Dispose();
            Brushes.Clear();
            Pens.Clear();
            Fonts.Clear();
        }
    }
}
#pragma warning restore CA1416

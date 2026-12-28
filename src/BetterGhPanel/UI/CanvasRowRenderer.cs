using System;
using System.Drawing;
using System.Globalization;

// Rhino supplies System.Drawing on the Grasshopper canvas.
#pragma warning disable CA1416
namespace BetterGhPanel.UI
{
    // Every cell shares one baseline in canvas units, independent of display DPI.
    // Capacity comes from the entire captured tree, never the filtered result or viewport.
    internal sealed class CanvasRowRenderer : IDisposable
    {
        private const float Baseline = 12.5f;
        private static readonly string MonospaceName = FindMonospaceName();
        private readonly Font _number = MonospaceFont(11);
        private readonly Font _index = MonospaceFont(8);
        private readonly StringFormat _format = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter,
            LineAlignment = StringAlignment.Near
        };
        private readonly float _indexWidth;
        internal float GutterWidth { get; }
        internal float SortedGutterWidth { get; }

        internal static Font MonospaceFont(float size) => new Font(MonospaceName, size, FontStyle.Regular, GraphicsUnit.Pixel);

        private static string FindMonospaceName()
        {
            // Prefer the readable native monospace on Windows/Mac, with a host fallback.
            foreach (string name in new[] { "Consolas", "Menlo" })
            {
                using var font = new Font(name, 11, FontStyle.Regular, GraphicsUnit.Pixel);
                if (string.Equals(font.Name, name, StringComparison.OrdinalIgnoreCase)) return name;
            }
            return FontFamily.GenericMonospace.Name;
        }

        internal CanvasRowRenderer(Graphics graphics, int totalItems, bool sorted)
        {
            int digits = Math.Max(1, totalItems).ToString(CultureInfo.InvariantCulture).Length;
            string capacity = new string('0', digits);
            float numberWidth = (float)Math.Ceiling(graphics.MeasureString(capacity, _number, PointF.Empty, _format).Width);
            _indexWidth = (float)Math.Ceiling(graphics.MeasureString("[" + capacity + "]", _index, PointF.Empty, _format).Width);
            SortedGutterWidth = Math.Max(54, 18 + numberWidth + _indexWidth);
            GutterWidth = sorted ? SortedGutterWidth : Math.Max(24, 12 + numberWidth);
        }

        internal void DrawAddress(Graphics graphics, RectangleF row, int viewNumber, int originalIndex, bool sorted, bool selected)
        {
            graphics.FillRectangle(CanvasPaint.Brush(selected ? PanelTheme.Rgb(209, 225, 211) : PanelTheme.Rgb(238, 242, 236)), row.X, row.Y, GutterWidth, row.Height);
            graphics.DrawLine(CanvasPaint.Pen(selected ? PanelTheme.Rgb(194, 213, 195) : PanelTheme.Rgb(223, 230, 220)),
                row.X + GutterWidth - 0.5f, row.Y, row.X + GutterWidth - 0.5f, row.Bottom);
            float indexStart = row.X + GutterWidth - 8 - _indexWidth;
            DrawCell(graphics, (sorted ? viewNumber : originalIndex).ToString(CultureInfo.InvariantCulture),
                _number, PanelTheme.Rgb(78, 92, 82),
                new RectangleF(row.X + 6, row.Y, sorted ? indexStart - row.X - 10 : GutterWidth - 12, row.Height), true);
            if (sorted)
                DrawCell(graphics, "[" + originalIndex.ToString(CultureInfo.InvariantCulture) + "]",
                    _index, PanelTheme.Rgb(107, 120, 111),
                    new RectangleF(indexStart, row.Y, _indexWidth, row.Height), true, 2);
        }

        private readonly StringFormat _wrapped = new StringFormat
        {
            FormatFlags = StringFormatFlags.LineLimit,
            Trimming = StringTrimming.None
        };

        private float _height;
        private int _page;
        private bool _measuring;
        internal bool HasMore { get; private set; }

        // Replay the actual cell layout under an empty clip so type labels, gutters
        // and partially visible columns reserve exactly the same width in both passes.
        internal float MeasureRow(Graphics graphics, float available, int page, Action layout)
        {
            _height = 17;
            _page = page;
            HasMore = false;
            var state = graphics.Save();
            try
            {
                graphics.SetClip(RectangleF.Empty);
                _measuring = true;
                _available = available;
                layout();
                return HasMore || page > 0 ? available : Math.Min(available, _height);
            }
            finally { _measuring = false; graphics.Restore(state); }
        }

        private float _available;
        internal void DrawValue(Graphics graphics, string value, Font textFont, Color color, RectangleF bounds, bool numeric)
        {
            if (bounds.Width <= 0) return;
            if (numeric || _available == 0)
            {
                if (!_measuring) DrawCell(graphics, value, numeric ? _number : textFont, color, bounds, numeric);
                return;
            }

            // Ask the same layout engine that draws the text where each page ends.
            // Limit each call for very large values without dropping the remainder.
            int start = 0;
            for (int page = 0; page <= _page && start < value.Length; page++)
            {
                int length = Math.Min(16384, value.Length - start);
                if (start + length < value.Length && char.IsHighSurrogate(value[start + length - 1])) length--;
                string text = value.Substring(start, length);
                var size = graphics.MeasureString(text, textFont, new SizeF(bounds.Width, _available), _wrapped, out int fit, out _);
                if (fit <= 0) return;
                start += fit;
                if (page != _page) continue;
                if (_measuring)
                {
                    _height = Math.Max(_height, (float)Math.Ceiling(size.Height) + 1);
                    HasMore |= start < value.Length;
                }
                else graphics.DrawString(text, textFont, CanvasPaint.Brush(color), bounds, _wrapped);
            }
        }

        internal void DrawNumber(Graphics graphics, string value, Color color, RectangleF bounds, bool rightAligned = true) =>
            DrawCell(graphics, value, _number, color, bounds, rightAligned);

        internal float MeasureNumber(Graphics graphics, string value) =>
            MeasureCell(graphics, value, _number);

        internal float MeasureCell(Graphics graphics, string value, Font font) =>
            (float)Math.Ceiling(graphics.MeasureString(CellText(value), font, PointF.Empty, _format).Width);

        private static string CellText(string value) =>
            (value.Length > 256 ? value.Substring(0, 253) + "…" : value).Replace('\r', ' ').Replace('\n', ' ');

        internal void DrawCell(Graphics graphics, string value, Font font, Color color, RectangleF bounds,
            bool rightAligned = false, float baselineOffset = 0)
        {
            if (bounds.Width <= 0) return;
            value = CellText(value);
            float ascent = font.Size * font.FontFamily.GetCellAscent(font.Style) / font.FontFamily.GetEmHeight(font.Style);
            float top = bounds.Y + Baseline + baselineOffset - ascent;
            _format.Alignment = rightAligned ? StringAlignment.Far : StringAlignment.Near;
            graphics.DrawString(value, font, CanvasPaint.Brush(color), new RectangleF(bounds.X, top, bounds.Width, bounds.Bottom - top), _format);
        }

        public void Dispose()
        {
            _number.Dispose();
            _index.Dispose();
            _format.Dispose();
            _wrapped.Dispose();
        }
    }
}
#pragma warning restore CA1416

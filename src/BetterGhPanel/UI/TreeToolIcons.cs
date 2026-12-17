using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Rhino supplies the host canvas drawing implementation on Windows and Mac.
#pragma warning disable CA1416
namespace BetterGhPanel.UI
{
    internal enum TreeToolIcon { Trim, Simplify, Flatten, Reverse, CreateSet, BranchStats, Clean }

    // Draw in canvas units so the glyphs stay crisp at every zoom and host DPI.
    internal static class TreeToolIcons
    {
        private static Color Muted => PanelTheme.Muted;
        private static Color Accent => PanelTheme.Accent;

        // An optional badge (Trim depth) sits at the lower right; the glyph moves left to clear it.
        internal static void Draw(Graphics g, RectangleF bounds, TreeToolIcon icon, bool active, string? badge = null, Font? badgeFont = null)
        {
            float size = Math.Min(16, Math.Min(bounds.Width, bounds.Height) - 4);
            if (size <= 0) return;
            if (active)
            {
                using (var brush = new SolidBrush(PanelTheme.Rgb(227, 237, 223))) g.FillRectangle(brush, bounds);
                using (var pen = new Pen(Accent)) g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            }
            var state = g.Save();
            try
            {
                bool badged = badge != null && badgeFont != null;
                g.TranslateTransform(bounds.X + (bounds.Width - size) / 2 - (badged ? 3 : 0), bounds.Y + (bounds.Height - size) / 2);
                g.ScaleTransform(size / 16, size / 16);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(active ? Accent : Muted, 1.2f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                })
                {
                    switch (icon)
                    {
                        case TreeToolIcon.Clean:
                            g.DrawLine(pen, 2.5f, 4, 13.5f, 4);
                            g.DrawLine(pen, 2.5f, 12, 13.5f, 12);
                            g.DrawLine(pen, 2.5f, 8, 3.5f, 8);
                            g.DrawLine(pen, 5.5f, 8, 6.5f, 8);
                            g.DrawLine(pen, 10, 6.5f, 13, 9.5f);
                            g.DrawLine(pen, 13, 6.5f, 10, 9.5f);
                            break;
                        case TreeToolIcon.BranchStats:
                            g.DrawLines(pen, new[] { new PointF(12.5f, 3.5f), new PointF(12.5f, 2.5f), new PointF(3.5f, 2.5f), new PointF(8.5f, 8), new PointF(3.5f, 13.5f), new PointF(12.5f, 13.5f), new PointF(12.5f, 12.5f) });
                            break;
                        case TreeToolIcon.CreateSet:
                            // Braces around a single member identify a set.
                            g.DrawLines(pen, new[] { new PointF(5, 2), new PointF(3.5f, 2), new PointF(3.5f, 6),
                                new PointF(2, 8), new PointF(3.5f, 10), new PointF(3.5f, 14), new PointF(5, 14) });
                            g.DrawLines(pen, new[] { new PointF(11, 2), new PointF(12.5f, 2), new PointF(12.5f, 6),
                                new PointF(14, 8), new PointF(12.5f, 10), new PointF(12.5f, 14), new PointF(11, 14) });
                            g.DrawEllipse(pen, 6.5f, 6.5f, 3, 3);
                            break;
                        case TreeToolIcon.Trim:
                            // A pruned tree, with a broken cut line above its branches.
                            g.DrawLine(pen, 2, 2.5f, 4, 2.5f);
                            g.DrawLine(pen, 7, 2.5f, 9, 2.5f);
                            g.DrawLine(pen, 12, 2.5f, 14, 2.5f);
                            g.DrawLine(pen, 8, 5, 8, 13.5f);
                            g.DrawLines(pen, new[] { new PointF(3, 5), new PointF(8, 9), new PointF(13, 5) });
                            g.DrawLine(pen, 5.5f, 13.5f, 10.5f, 13.5f);
                            break;
                        case TreeToolIcon.Simplify:
                            // Paths compress toward a shorter address. A funnel would read as "filter".
                            g.DrawLine(pen, 8, 3, 8, 13);
                            g.DrawLine(pen, 1.5f, 8, 5.5f, 8);
                            g.DrawLines(pen, new[] { new PointF(3.5f, 6), new PointF(5.5f, 8), new PointF(3.5f, 10) });
                            g.DrawLine(pen, 14.5f, 8, 10.5f, 8);
                            g.DrawLines(pen, new[] { new PointF(12.5f, 6), new PointF(10.5f, 8), new PointF(12.5f, 10) });
                            break;
                        case TreeToolIcon.Flatten:
                            g.DrawLine(pen, 8, 2.5f, 8, 10);
                            g.DrawLines(pen, new[] { new PointF(4, 6.5f), new PointF(8, 10.5f), new PointF(12, 6.5f) });
                            g.DrawLine(pen, 2.5f, 13.5f, 13.5f, 13.5f);
                            break;
                        case TreeToolIcon.Reverse:
                            // Opposed directions distinguish reverse order from reset.
                            g.DrawLine(pen, 4.5f, 13, 4.5f, 3);
                            g.DrawLines(pen, new[] { new PointF(1.5f, 6), new PointF(4.5f, 3), new PointF(7.5f, 6) });
                            g.DrawLine(pen, 11.5f, 3, 11.5f, 13);
                            g.DrawLines(pen, new[] { new PointF(8.5f, 10), new PointF(11.5f, 13), new PointF(14.5f, 10) });
                            break;
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
            if (badge != null && badgeFont != null) DrawBadge(g, bounds, badge, badgeFont);
        }

        // A smaller version of the set-count badge: a rounded, outlined pill.
        private static void DrawBadge(Graphics g, RectangleF bounds, string text, Font font)
        {
            using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            float width = Math.Max(9, g.MeasureString(text, font, PointF.Empty, format).Width + 4);
            // Raised clear of the active underline at Bottom - 1.
            var pill = new RectangleF(bounds.Right - width - 1, bounds.Bottom - 14, width, 11);
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var shape = PillPath(pill, 5);
                using (var fill = new SolidBrush(PanelTheme.Background)) g.FillPath(fill, shape);
                using (var border = new Pen(PanelTheme.Rgb(158, 182, 141))) g.DrawPath(border, shape);
                using var brush = new SolidBrush(Accent);
                g.DrawString(text, font, brush, new RectangleF(pill.X, pill.Y + 0.5f, pill.Width, pill.Height), format);
            }
            finally { g.Restore(state); }
        }

        // A rectangle with rounded corners: badges, chips, the capsule and the copy glyph.
        internal static GraphicsPath PillPath(RectangleF bounds, float corner)
        {
            var shape = new GraphicsPath();
            shape.AddArc(bounds.X, bounds.Y, corner, corner, 180, 90);
            shape.AddArc(bounds.Right - corner, bounds.Y, corner, corner, 270, 90);
            shape.AddArc(bounds.Right - corner, bounds.Bottom - corner, corner, corner, 0, 90);
            shape.AddArc(bounds.X, bounds.Bottom - corner, corner, corner, 90, 90);
            shape.CloseFigure();
            return shape;
        }
    }
}
#pragma warning restore CA1416

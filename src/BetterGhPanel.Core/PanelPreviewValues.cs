using System;
using System.Drawing;
using System.Globalization;

namespace BetterGhPanel.Core
{
    public enum PanelDotPlacement { Centre, BoxTop, BoxBottom }
    public enum PanelValuePalette { Off, Viridis, Heat, BlueWhiteRed }
    internal enum PanelLabelSource { Off, Data, Paired, PairedAndData }

    /// <summary>Captured dot value. Pending replacements can retain a published number until measured.</summary>
    public readonly struct PanelPreviewValue
    {
        public PanelPreviewValue(string metric, string unit, double? number, string text, bool pending = false)
            : this(metric, unit, number, text, pending, null, false) { }
        private PanelPreviewValue(string metric, string unit, double? number, string text, bool pending, string? labelText, bool category)
        { Metric = metric; Unit = unit; Number = number; Text = text; Pending = pending; Key = metric + "\n" + unit; LabelText = labelText; Category = category; }
        public string Metric { get; }
        public string Unit { get; }
        public double? Number { get; }
        public string Text { get; }
        public bool Pending { get; }
        public string Key { get; }
        internal string? LabelText { get; }
        internal bool Category { get; }
        internal static PanelPreviewValue FromCategory(string text) =>
            new PanelPreviewValue("", "", null, text, false, PanelValuePresentation.Visualize(text), true);
        internal string ValueText => LabelText ?? (Pending ? "…" : Number.HasValue ? Text : "");
        internal PanelPreviewValue WithLabel(string text, bool pending) =>
            new PanelPreviewValue(Metric ?? "", Unit ?? "", Number, Text ?? "", Pending || pending, text, Category);
        public PanelPreviewValue RetainNumber(PanelPreviewValue previous) => Pending && !Number.HasValue && previous.Number.HasValue &&
            (string.IsNullOrEmpty(Metric) || Metric == previous.Metric) && (string.IsNullOrEmpty(Unit) || Unit == previous.Unit)
                ? new PanelPreviewValue(previous.Metric, previous.Unit, previous.Number, previous.Text, true, LabelText, false) : this;
        public string Label(int? order, bool values) => (order?.ToString(CultureInfo.InvariantCulture) ?? "") +
            (values && ValueText.Length > 0 ? (order.HasValue ? " · " : "") + ValueText : "");
    }

    public sealed class PanelPreviewRange
    {
        public PanelPreviewRange(PanelPreviewValue value)
        { Metric = value.Metric; Unit = value.Unit; Min = Max = value.Number!.Value; MinText = MaxText = NumberText(value.Text); }
        public string Metric { get; }
        public string Unit { get; }
        public double Min { get; private set; }
        public double Max { get; private set; }
        public string MinText { get; private set; }
        public string MaxText { get; private set; }
        public void Add(double value, string? text = null)
        {
            if (value < Min) { Min = value; if (text != null) MinText = NumberText(text); }
            if (value > Max) { Max = value; if (text != null) MaxText = NumberText(text); }
        }
        private string NumberText(string text) => Unit.Length > 0 && text.EndsWith(" " + Unit, StringComparison.Ordinal)
            ? text.Substring(0, text.Length - Unit.Length - 1) : text;
        public int Bucket(double value)
        {
            if (Min == Max) return PanelPreviewValues.Buckets / 2;
            double span = Max - Min;
            double fraction = double.IsInfinity(span) ? (value / 2 - Min / 2) / (Max / 2 - Min / 2) : (value - Min) / span;
            return (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * (PanelPreviewValues.Buckets - 1));
        }
    }

    public static class PanelPreviewValues
    {
        public const int Buckets = 65;
        internal const int CategoryFirst = 1 + 3 * Buckets;
        internal const int CategoryCount = 10;
        internal const int OtherCategory = CategoryFirst + CategoryCount;
        internal const int MatchColour = OtherCategory + 1;
        internal const int NoMatchRed = MatchColour + 1;
        internal const int NoMatchGrey = NoMatchRed + 1;
        internal const int NoMatchGhosted = NoMatchGrey + 1;
        public const int ColourCount = NoMatchGhosted + 1;
        private static readonly int[] Categories = { 0x3b6fd8, 0xe08a1e, 0x8a4fc7, 0x168795, 0xda6096, 0x82700b, 0x344979, 0x835136, 0x39a8c9, 0xa170bb };
        internal static Color SpecialColour(int id) => id switch
        {
            MatchColour => Color.FromArgb(63, 174, 73),
            NoMatchRed => Color.FromArgb(217, 68, 58),
            NoMatchGrey => Color.FromArgb(139, 143, 148),
            NoMatchGhosted => Color.FromArgb(77, 189, 193, 197),
            OtherCategory => Color.FromArgb(145, 145, 145),
            _ => Color.FromArgb(unchecked((int)0xff000000) | Categories[id - CategoryFirst])
        };

        internal static int NoMatchColour(PanelNoMatchStyle style) => style switch
        {
            PanelNoMatchStyle.Red => NoMatchRed,
            PanelNoMatchStyle.Ghosted => NoMatchGhosted,
            _ => NoMatchGrey
        };
        internal static bool IsNoMatch(int id) => id is NoMatchRed or NoMatchGrey or NoMatchGhosted;

        internal static PanelNoMatchStyle RestoreNoMatchStyle(int? saved) =>
            saved is int value && Enum.IsDefined(typeof(PanelNoMatchStyle), value) ? (PanelNoMatchStyle)value : PanelNoMatchStyle.Grey;
        private static readonly int[][] Stops = {
            new[] { 0x440154, 0x3b528b, 0x21918c, 0x5ec962, 0xfde725 },
            new[] { 0x000004, 0x51127c, 0xb73779, 0xfc8961, 0xfcfdbf },
            new[] { 0x2166ac, 0x92c5de, 0xf7f7f7, 0xf4a582, 0xb2182b }
        };
        public static string PaletteLabel(PanelValuePalette palette) => palette == PanelValuePalette.BlueWhiteRed ? "Blue–white–red" : palette.ToString();
        public static string PlacementLabel(PanelDotPlacement placement) => placement == PanelDotPlacement.BoxTop ? "Box top" : placement == PanelDotPlacement.BoxBottom ? "Box bottom" : "Centre";
        public static Color Colour(PanelValuePalette palette, int bucket, bool reverse)
        {
            if (palette == PanelValuePalette.Off) return Color.FromArgb(215, 221, 215);
            double t = Math.Max(0, Math.Min(Buckets - 1, bucket)) / (double)(Buckets - 1);
            if (reverse) t = 1 - t;
            t *= 4;
            int i = Math.Min(3, (int)t); double f = t - i;
            var stops = Stops[(int)palette - 1]; int a = stops[i], b = stops[i + 1];
            int Channel(int shift) => (int)Math.Floor(((a >> shift) & 255) + (((b >> shift) & 255) - ((a >> shift) & 255)) * f + .5);
            return Color.FromArgb(Channel(16), Channel(8), Channel(0));
        }
        public static Color TextColour(Color fill)
        {
            double Linear(byte channel) { double n = channel / 255.0; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
            double l = .2126 * Linear(fill.R) + .7152 * Linear(fill.G) + .0722 * Linear(fill.B);
            return (l + .05) / .05 >= 1.05 / (l + .05) ? Color.Black : Color.White;
        }

        public static PanelPreviewValue Sample(PanelSnapshot snapshot, PanelRow row, PanelSearchMode search, PanelGeometryInfo? measured, int decimals, double factor, PanelFormula? formula = null)
        {
            if (!row.IsValid || row.IsNull) return default;
            var geometry = measured ?? row.GeometryInfo;
            var mode = search;
            bool explicitMetric = mode == PanelSearchMode.Length || mode == PanelSearchMode.Area || mode == PanelSearchMode.Volume ||
                mode == PanelSearchMode.X || mode == PanelSearchMode.Y || mode == PanelSearchMode.Z ||
                PanelProperties.IsProperty(mode) && PanelProperties.Kind(mode) == PanelPropertyKind.Number;
            if (!explicitMetric)
            {
                if (geometry == null) return default;
                if (geometry.CanMeasure && !geometry.MeasurementUnavailable && !geometry.Value.HasValue)
                    return new PanelPreviewValue(geometry.MetricName, "", null, "", pending: true);
                if (geometry.MetricName == "Radius" && geometry.Value.HasValue)
                {
                    // The same arithmetic as FormatGeometry, which shows unavailable otherwise.
                    double raw = geometry.Value.Value;
                    if (!(raw >= 0) || double.IsInfinity(raw)) return default;
                    double radius = PanelUnits.Transform(PanelUnits.ConvertGeometry(raw, geometry.Power, geometry.Units, snapshot.UnitConversion),
                        PanelUnitConversion.None, factor, decimals, formula);
                    if (double.IsNaN(radius) || double.IsInfinity(radius)) return default;
                    string radiusText = PanelUnits.FormatGeometry(raw, geometry.Power, geometry.Units, snapshot.UnitConversion, decimals, roundUpFactor: factor, formula: formula);
                    return new PanelPreviewValue("Radius", PanelPropertyValue.Numeric(1, geometry.Power, geometry.Units).UnitSymbol(snapshot.UnitConversion),
                        Shown(radius, decimals), radiusText);
                }
                if (geometry.MetricName != "Length" && geometry.MetricName != "Area" && geometry.MetricName != "Volume") return default;
                mode = geometry.MetricName == "Length" ? PanelSearchMode.Length : geometry.MetricName == "Area" ? PanelSearchMode.Area : PanelSearchMode.Volume;
            }
            string metric = PanelProperties.IsProperty(mode) ? PanelProperties.Label(mode) : mode.ToString();
            string unit = PanelFilterValue.UnitSymbol(snapshot, row, mode, geometry);
            bool axis = mode == PanelSearchMode.X || mode == PanelSearchMode.Y || mode == PanelSearchMode.Z;
            bool vector = axis && row.TypeName.IndexOf("Vector", StringComparison.OrdinalIgnoreCase) >= 0;
            if (vector) metric = "Vector " + metric;
            var value = PanelFilterValue.OutputValue(snapshot, row, mode, geometry, decimals, factor, formula);
            string text = PanelFilterValue.Format(snapshot, row, mode, decimals, geometry, roundUpFactor: factor, formula: formula);
            if (value?.Kind == PanelPropertyKind.Number && !double.IsNaN(value.Number) && !double.IsInfinity(value.Number))
            {
                // Length, area and volume colour by the number they show.
                double number = axis || PanelProperties.IsProperty(mode) ? value.Number : Shown(value.Number, decimals);
                if (axis && unit.Length > 0) text += " " + unit;
                return new PanelPreviewValue(metric, unit, number, text);
            }
            return new PanelPreviewValue(metric, unit, null, "", text == "measuring…");
        }

        // Automatic geometry text shows six significant digits (FormatGeometry's G6);
        // GeneralValue is the double that text parses to. Explicit decimals are
        // already the presented number.
        private static double Shown(double number, int decimals) => decimals < 0 ? PanelNumber.GeneralValue(number, 6) : number;
    }
}

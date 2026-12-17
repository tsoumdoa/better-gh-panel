using System.Collections.Generic;

namespace BetterGhPanel.Core
{
    /// <summary>Immutable geometry presentation data; contains no live geometry.</summary>
    public sealed class PanelGeometryInfo
    {
        private double? _additionalLength;

        public PanelGeometryInfo(string description, double? value = null, int power = 1, string units = "units",
            string metricName = "Length", string metricLabel = "L", bool canMeasure = false, string? details = null,
            bool measurementUnavailable = false, bool hasArea = false, double? areaValue = null)
        {
            Description = description;
            Value = value;
            Power = power;
            Units = units;
            MetricName = metricName;
            MetricLabel = metricLabel;
            CanMeasure = canMeasure;
            Details = details ?? description;
            MeasurementUnavailable = measurementUnavailable;
            HasArea = hasArea;
            AreaValue = areaValue;
            Properties = PanelProperties.Empty;
        }

        // Copies share only immutable members: strings, values and a frozen property map.
        private PanelGeometryInfo Copy() => (PanelGeometryInfo)MemberwiseClone();

        public IReadOnlyDictionary<PanelSearchMode, PanelPropertyValue?> Properties { get; private set; }
        public PanelGeometryInfo WithProperties(IReadOnlyDictionary<PanelSearchMode, PanelPropertyValue?> properties)
        {
            var copy = Copy();
            copy.Properties = PanelProperties.Freeze(properties);
            return copy;
        }

        public string Description { get; }
        public double? Value { get; private set; }
        public int Power { get; }
        public string Units { get; }
        public string MetricName { get; }
        public string MetricLabel { get; }
        public bool CanMeasure { get; private set; }
        public string Details { get; }
        /// <summary>A completed measurement failed; unlike a pending status, this belongs to stable row presentation.</summary>
        public bool MeasurementUnavailable { get; private set; }
        public bool HasArea { get; }
        public double? AreaValue { get; private set; }

        public PanelGeometryInfo WithUnavailableMeasurement()
        {
            var copy = Copy();
            copy.Value = null;
            copy.CanMeasure = false;
            copy.MeasurementUnavailable = true;
            copy.AreaValue = null;
            return copy;
        }

        /// <summary>Includes a second, unit-aware length in details without changing the compact metric.</summary>
        public PanelGeometryInfo WithAdditionalLength(double length)
        {
            var copy = Copy();
            copy._additionalLength = length;
            return copy;
        }

        public string FormatCompact(PanelUnitConversion conversion, int decimals, double roundUpFactor = 0, PanelFormula? formula = null) =>
            FormatCompact(conversion, decimals, roundUpFactor, formula, out _);

        internal string FormatCompact(PanelUnitConversion conversion, int decimals, double roundUpFactor, PanelFormula? formula, out bool unavailable)
        {
            string value = Value.HasValue ? FormatValue(conversion, decimals, roundUpFactor, formula) : "";
            unavailable = value == "unavailable";
            return Description + (Value.HasValue ? (Description.Length == 0 ? "" : " · ") + (MetricLabel.Length == 0 ? "" : MetricLabel + " ") + value : "");
        }

        public string FormatDetails(PanelUnitConversion conversion, int decimals, double roundUpFactor = 0, PanelFormula? formula = null) =>
            (Value.HasValue ? MetricName + ": " + FormatValue(conversion, decimals, roundUpFactor, formula) + "\n" : "") +
            (AreaValue.HasValue ? "Area: " + PanelUnits.FormatGeometry(AreaValue.Value, 2, Units, conversion, decimals, roundUpFactor: roundUpFactor, formula: formula) + "\n" : "") +
            (_additionalLength.HasValue ? "Length: " + PanelUnits.FormatGeometry(_additionalLength.Value, 1, Units, conversion, decimals, roundUpFactor: roundUpFactor, formula: formula) + "\n" : "") +
            Details;

        private string FormatValue(PanelUnitConversion conversion, int decimals, double roundUpFactor = 0, PanelFormula? formula = null) =>
            PanelUnits.FormatGeometry(Value!.Value, Power, Units, conversion, decimals, roundUpFactor: roundUpFactor, formula: formula);
    }
}

using System;
using System.Linq;
using BetterGhPanel.Core;
using Xunit;
using static BetterGhPanel.Core.PanelUnitConversion;

public class UnitConversionTests
{
    [Fact]
    public void SavedIdsAreStable() => Assert.Equal(new[] { None, MillimetersToMeters, MetersToMillimeters,
        SquareMillimetersToSquareMeters, SquareMetersToSquareMillimeters, RadiansToDegrees, DegreesToRadians,
        CubicMillimetersToCubicMeters, CubicMetersToCubicMillimeters },
        Enumerable.Range(0, Enum.GetValues(typeof(PanelUnitConversion)).Length).Select(id => (PanelUnitConversion)id));

    // 25/3 tells division from multiplication by a rounded reciprocal, which would change values on the wire.
    [Theory]
    [InlineData(None, 25.0 / 3)]
    [InlineData(MillimetersToMeters, 25.0 / 3 / 1000)]
    [InlineData(MetersToMillimeters, 25.0 / 3 * 1000)]
    [InlineData(SquareMillimetersToSquareMeters, 25.0 / 3 / 1000000)]
    [InlineData(SquareMetersToSquareMillimeters, 25.0 / 3 * 1000000)]
    [InlineData(CubicMillimetersToCubicMeters, 25.0 / 3 / 1000000000)]
    [InlineData(CubicMetersToCubicMillimeters, 25.0 / 3 * 1000000000)]
    [InlineData(RadiansToDegrees, 25.0 / 3 * (180 / Math.PI))]
    [InlineData(DegreesToRadians, 25.0 / 3 * (Math.PI / 180))]
    [InlineData((PanelUnitConversion)9, 25.0 / 3)] // Saved by a newer version.
    public void ConvertsExactly(PanelUnitConversion conversion, double expected) =>
        Assert.Equal(expected, PanelUnits.Convert(25.0 / 3, conversion));

    [Theory]
    [InlineData(1000, 1, "mm", MillimetersToMeters, "1 m")]
    [InlineData(1000000, 2, "mm", SquareMillimetersToSquareMeters, "1 m²")]
    [InlineData(1000000000, 3, "mm", CubicMillimetersToCubicMeters, "1 m³")]
    [InlineData(1, 1, "m", MetersToMillimeters, "1000 mm")]
    [InlineData(1, 2, "m", SquareMetersToSquareMillimeters, "1e+06 mm²")]
    [InlineData(1, 3, "m", CubicMetersToCubicMillimeters, "1e+09 mm³")]
    [InlineData(1000, 2, "mm", MillimetersToMeters, "1000 mm²")] // A length conversion leaves areas alone.
    [InlineData(1000, 1, "m", MillimetersToMeters, "1000 m")]
    public void GeometryConvertsOnlyMatchingUnits(double value, int power, string units, PanelUnitConversion conversion, string expected) =>
        Assert.Equal(expected, PanelUnits.FormatGeometry(value, power, units, conversion, -1), ignoreCase: true);
}

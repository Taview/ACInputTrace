using System.Globalization;
using ACInputTrace.Viewer.Presentation;
using ACInputTrace.Viewer.Resources;
using Xunit;

namespace ACInputTrace.Viewer.Tests;

public sealed class DeltaReadoutTests
{
    [Theory]
    [InlineData(0.138, DeltaDirection.Loss, "+0.138 s")]
    [InlineData(-0.138, DeltaDirection.Gain, "-0.138 s")]
    [InlineData(0, DeltaDirection.Equal, "0.000 s")]
    [InlineData(0.00049, DeltaDirection.Equal, "0.000 s")]
    [InlineData(-0.00049, DeltaDirection.Equal, "0.000 s")]
    [InlineData(0.0005, DeltaDirection.Loss, "+0.001 s")]
    [InlineData(-0.0005, DeltaDirection.Gain, "-0.001 s")]
    public void ColorDirectionMatchesDisplayedMilliseconds(double value, DeltaDirection direction, string text)
    {
        var readout = DeltaReadout.From(value);
        Assert.Equal(direction, readout.Direction);
        Assert.Equal(text.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator), readout.Text);
    }

    [Fact]
    public void MissingValueIsNeitherGainNorLoss()
    {
        var readout = DeltaReadout.From(null);
        Assert.Equal(DeltaDirection.Unavailable, readout.Direction);
        Assert.Equal(UiText.NotAvailable, readout.Text);
    }
}

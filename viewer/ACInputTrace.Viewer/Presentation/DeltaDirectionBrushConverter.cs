using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Maps the shared delta classification to the viewer theme.</summary>
public sealed class DeltaDirectionBrushConverter : IValueConverter
{
    public Brush LossBrush { get; set; } = null!;
    public Brush GainBrush { get; set; } = null!;
    public Brush EqualBrush { get; set; } = null!;
    public Brush UnavailableBrush { get; set; } = null!;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        DeltaDirection.Loss => LossBrush,
        DeltaDirection.Gain => GainBrush,
        DeltaDirection.Equal => EqualBrush,
        _ => UnavailableBrush
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

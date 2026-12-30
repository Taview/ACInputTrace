using System.Globalization;
using System.Windows.Data;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Viewer.Resources;

namespace ACInputTrace.Viewer.Presentation;

internal static class SectionDisplay
{
    public static string Name(TrackSection section) => section.Number == 0 ? UiText.FullCircuit :
        string.Format(UiText.CornerNumberFormat, section.Number);
}

public sealed class SectionNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is TrackSection section ? SectionDisplay.Name(section) : UiText.NotAvailable;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

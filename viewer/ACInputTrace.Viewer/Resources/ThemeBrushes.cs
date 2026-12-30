using System.Windows;
using System.Windows.Media;

namespace ACInputTrace.Viewer.Resources;

/// <summary>Resolves shared, immutable theme resources for custom drawing surfaces.</summary>
internal static class ThemeBrushes
{
    public static Brush Get(string key)
    {
        var brush = (Brush)Application.Current.FindResource(key);
        if (brush.IsFrozen) return brush;
        var immutable = brush.Clone();
        immutable.Freeze();
        return immutable;
    }
}

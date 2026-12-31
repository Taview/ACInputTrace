using System.Reflection;
using ACInputTrace.Viewer.Resources;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Identifies the compiled viewer, not the current runtime working directory.</summary>
public static class ViewerBuildInfo
{
    private static readonly Assembly ViewerAssembly = typeof(ViewerBuildInfo).Assembly;

    public static string FullVersion { get; } =
        ViewerAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? ViewerAssembly.GetName().Version?.ToString() ?? UiText.NotAvailable;

    public static string DisplayVersion { get; } = FormatVersion(FullVersion);

    private static string FormatVersion(string version)
    {
        var separator = version.IndexOf('+');
        if (separator >= 0)
        {
            var revision = version[(separator + 1)..].Split('.').Last();
            if (revision.Length is 40 or 64 && revision.All(Uri.IsHexDigit))
                return string.Format(UiText.BuildVersionFormat, version[..separator], revision[..8]);
        }
        return string.Format(UiText.BuildVersionWithoutRevisionFormat, version);
    }
}

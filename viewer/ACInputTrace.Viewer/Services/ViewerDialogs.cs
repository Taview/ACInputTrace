using System.IO;
using System.Windows;
using ACInputTrace.Viewer.Resources;
using Microsoft.Win32;

namespace ACInputTrace.Viewer.Services;

public interface IViewerDialogs
{
    string? SelectTelemetryFolder(string? initialFolder);
}

internal sealed class ViewerDialogs : IViewerDialogs
{
    public string? SelectTelemetryFolder(string? initialFolder)
    {
        var dialog = new OpenFolderDialog { Title = UiText.SelectTelemetryFolder };
        if (Directory.Exists(initialFolder)) dialog.InitialDirectory = initialFolder!;
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }
}

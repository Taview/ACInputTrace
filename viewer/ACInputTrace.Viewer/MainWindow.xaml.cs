using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ACInputTrace.Viewer.Presentation;

namespace ACInputTrace.Viewer;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindowTheme.ApplyDarkCaption(this);
    }

    // Keep playback shortcuts from stealing keyboard input from interactive controls.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (DataContext is not ViewerViewModel { IsReplaySelected: true } viewModel ||
            Keyboard.FocusedElement is Selector or RangeBase or ButtonBase or TextBox or Thumb) return;
        ICommand? command = e.Key switch
        {
            Key.Space => viewModel.Replay.TogglePlaybackCommand,
            Key.Left => viewModel.Replay.PreviousSampleCommand,
            Key.Right => viewModel.Replay.NextSampleCommand,
            _ => null
        };
        if (command?.CanExecute(null) != true) return;
        command.Execute(null);
        e.Handled = true;
    }
}

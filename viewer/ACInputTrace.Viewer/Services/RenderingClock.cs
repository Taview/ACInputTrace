using System.Windows.Media;

namespace ACInputTrace.Viewer.Services;

/// <summary>Provides elapsed render time on the WPF dispatcher.</summary>
internal sealed class RenderingClock : IDisposable
{
    private readonly Action<TimeSpan> tick;
    private TimeSpan? previousFrameTime;

    public RenderingClock(Action<TimeSpan> tick)
    {
        this.tick = tick;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs rendering) return;
        var now = rendering.RenderingTime;
        if (previousFrameTime is { } previous && now > previous)
            tick(now - previous);
        previousFrameTime = now;
    }

    public void Dispose() => CompositionTarget.Rendering -= OnRendering;
}

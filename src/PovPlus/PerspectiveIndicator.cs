namespace PovPlus;

// Follow the resolved view, not key presses or pending transitions. An absent
// world (or a disabled HUD) clears the baseline without announcing re-entry.
internal struct PerspectiveIndicator
{
    private const int DurationMs = 1600, FadeMs = 300;
    private long hideAt;
    internal PovPerspective? View { get; private set; }

    internal void Observe(PovPerspective? current, long now)
    {
        if (View == current) return;
        hideAt = View.HasValue && current.HasValue ? now + DurationMs : 0;
        View = current;
    }

    internal readonly float Opacity(long now)
    {
        if (now >= hideAt) return 0;
        var remaining = hideAt - now;
        if (remaining >= FadeMs) return 1;
        var t = remaining / (float)FadeMs;
        return t * t * (3 - 2 * t);
    }
}

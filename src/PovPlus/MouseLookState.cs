namespace PovPlus;

// Input edges belong to the real keyboard, not to a render frame or repeat event.
internal sealed class MouseLookState
{
    private bool previousKey;
    private bool released;
    private int binding = -1;
    private enum Mode { HoldToRelease, ToggleToRelease, ToggleToCapture }
    private Mode mode;
    internal bool Captured { get; private set; }
    internal void Suspend() => Captured = false;

    internal bool Update(bool eligible, bool paused, bool keyDown, bool toggleMode, int bindingId, bool mouseDown,
        bool captureOnEntry = true)
    {
        if (!eligible)
        {
            Reset();
            return false;
        }
        var nextMode = !captureOnEntry ? Mode.ToggleToCapture :
            toggleMode ? Mode.ToggleToRelease : Mode.HoldToRelease;
        if (binding != bindingId || mode != nextMode)
        {
            binding = bindingId;
            mode = nextMode;
            released = mode == Mode.ToggleToCapture;
            // A key already held on entry or while rebinding is not a new press.
            previousKey = keyDown;
        }
        var pressed = keyDown && !previousKey;
        previousKey = keyDown;
        // Opening settings / typing must not turn a key typed there into a toggle.
        if (paused) return Captured = false;
        if (mode != Mode.HoldToRelease)
        {
            if (pressed) released = !released;
        }
        else released = keyDown;
        // Do not start capture in the middle of a click or UI drag.
        return Captured = !released && (Captured || !mouseDown);
    }

    internal void Reset()
    {
        Captured = released = previousKey = false;
        binding = -1;
    }
}

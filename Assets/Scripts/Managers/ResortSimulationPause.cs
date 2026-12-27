using UnityEngine;

// A second focus loss during recovery must not replace the original speed with zero.
internal sealed class ResortSimulationPause
{
    private float previousSpeed;
    public bool Held { get; private set; }

    public void Hold()
    {
        if (Held) return;
        previousSpeed = Time.timeScale;
        Time.timeScale = 0f;
        Held = true;
    }

    public bool TryResume(bool away, bool waitingForSnapshot, bool readingSummary)
    {
        if (!Held || away || waitingForSnapshot || readingSummary) return false;
        Release();
        return true;
    }

    public void Release()
    {
        if (!Held) return;
        Time.timeScale = previousSpeed;
        Held = false;
    }
}

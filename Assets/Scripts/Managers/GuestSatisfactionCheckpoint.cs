using UnityEngine;

// A local score belongs only to the unfinished wave on this device.
// A new server checkpoint always takes precedence over an older local value.
internal sealed class GuestSatisfactionCheckpoint
{
    private string key;

    internal bool TryRestore(string saveId, int day, int completedWave, float serverScore, out float score)
    {
        string nextKey = $"TeamWape.Satisfaction.{saveId}.{day}.{completedWave}";
        score = serverScore;
        if (key == nextKey) return false;
        key = nextKey;
        float local = PlayerPrefs.GetFloat(key, serverScore);
        if (float.IsFinite(local) && local >= 0f && local <= 100f) score = local;
        return true;
    }

    internal void Save(float score)
    {
        if (key != null) PlayerPrefs.SetFloat(key, score);
    }

    internal void StartWave()
    {
        if (key != null) PlayerPrefs.DeleteKey(key);
    }
}

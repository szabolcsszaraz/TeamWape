using System;
using UnityEngine;

// The API serializes actions. A wave can finish while an action is still in flight.
internal sealed class AutosaveJournal
{
    internal const string Wave = "/api/waves/complete";
    private readonly string actionKey;
    private readonly string waveKey;

    internal AutosaveJournal(string saveId)
    {
        string prefix = "TeamWape.Pending." + Guid.Parse(saveId).ToString("N");
        actionKey = prefix + ".action";
        waveKey = prefix + ".wave";
    }

    private static bool IsAction(string path)
    {
        switch (path)
        {
            case "/api/buildings/upgrade":
            case "/api/buildings/skip-upgrade":
            case "/api/buildings/repair":
            case "/api/buildings/skip-repair":
            case "/api/production/collect":
            case "/api/production/upgrade":
            case "/api/inventory/convert":
            case "/api/workers/upgrade":
            case "/api/workers/transfer":
            case "/api/areas/unlock":
            case "/api/services/boost":
            case "/api/player/next-day":
                return true;
            default:
                return false;
        }
    }

    private string Key(string path) => path == Wave ? waveKey : actionKey;

    internal bool TryWrite(string path, string body)
    {
        if (path != Wave && !IsAction(path)) return false;
        string key = Key(path);
        string record = path + "\n" + body;
        if (PlayerPrefs.HasKey(key) && PlayerPrefs.GetString(key) != record) return false;
        try
        {
            PlayerPrefs.SetString(key, record);
            PlayerPrefs.Save();
            return true;
        }
        catch (PlayerPrefsException)
        {
            return false;
        }
    }

    internal bool TryRead(out string path, out string body)
    {
        foreach (string key in new[] { actionKey, waveKey })
        {
            if (!PlayerPrefs.HasKey(key)) continue;
            string record = PlayerPrefs.GetString(key);
            int separator = record.IndexOf('\n');
            if (separator > 0)
            {
                path = record.Substring(0, separator);
                body = record.Substring(separator + 1);
                if ((key == waveKey ? path == Wave : IsAction(path)) &&
                    body.Length <= 4096 && body.StartsWith("{") && body.EndsWith("}")) return true;
            }

            Debug.LogWarning("[API] Invalid autosave entry. Restoring server state.");
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
        path = body = null;
        return false;
    }

    internal void Complete(string path)
    {
        PlayerPrefs.DeleteKey(Key(path));
        PlayerPrefs.Save();
    }
}

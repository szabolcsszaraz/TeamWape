using System;
using UnityEngine;

// Runs in two separate Unity processes with isolated PlayerPrefs.
public static class AutosaveTest
{
    private const string Save = "ff4d5061-f735-42d7-9060-aef2b7bd3e89";
    private const string Upgrade = "/api/workers/upgrade";
    private const string ActionBody = "{\"worker_key\":\"worker_01\",\"request_id\":\"1234567890abcdef1234567890abcdef\"}";
    private const string WaveBody = "{\"wave_number\":1,\"day_number\":1,\"total_requests\":0,\"successful_requests\":0,\"performance\":0}";

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    public static void BeforeQuit()
    {
        var journal = new AutosaveJournal(Save);
        Check(!journal.TryWrite("/api/player/resume", "{}"), "Unexpected endpoint accepted");
        Check(journal.TryWrite(Upgrade, ActionBody), "Purchase not recorded");
        Check(!journal.TryWrite(Upgrade, "{}"), "Pending purchase overwritten");
        Check(journal.TryWrite(AutosaveJournal.Wave, WaveBody), "Wave not recorded");
        Check(journal.TryWrite(AutosaveJournal.Wave, WaveBody), "Duplicate checkpoint rejected");
        Debug.Log("BeforeQuit passed");
    }

    public static void AfterRestart()
    {
        var other = new AutosaveJournal(Guid.NewGuid().ToString());
        Check(!other.TryRead(out _, out _), "Different save inherited requests");
        var journal = new AutosaveJournal(Save);
        Check(journal.TryRead(out string path, out string body) && path == Upgrade && body == ActionBody,
            "Purchase missing, reordered or request ID changed");
        journal.Complete(path);
        Check(journal.TryRead(out path, out body) && path == AutosaveJournal.Wave && body == WaveBody,
            "Wave missing or changed");
        journal.Complete(path);
        Check(!journal.TryRead(out _, out _), "Acknowledged requests remain");
        Debug.Log("AfterRestart passed");
    }
}

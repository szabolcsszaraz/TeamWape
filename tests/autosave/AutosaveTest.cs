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
        var score = new GuestSatisfactionCheckpoint();
        Check(score.TryRestore(Save, 4, 3, 80f, out float value) && value == 80f, "Missing server score");
        score.Save(92.5f);
        PlayerPrefs.Save();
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
        var score = new GuestSatisfactionCheckpoint();
        Check(score.TryRestore(Save, 4, 3, 80f, out float value) && value == 92.5f, "Interrupted score lost");
        Check(!score.TryRestore(Save, 4, 3, 80f, out _), "Refresh overwrote active score");
        var otherScore = new GuestSatisfactionCheckpoint();
        Check(otherScore.TryRestore(Guid.NewGuid().ToString(), 4, 3, 0f, out value) && value == 0f,
            "Another save inherited satisfaction");
        Check(otherScore.TryRestore(Save, 5, 4, 75f, out value) && value == 75f, "Stale score replaced a new wave");
        score.StartWave();
        Check(new GuestSatisfactionCheckpoint().TryRestore(Save, 4, 3, 80f, out value) && value == 80f,
            "New wave retained the interrupted score");
        Check(ServiceCondition.Evaluate(false, false, 5, 3) == ServiceLoadState.Inactive, "Ruins accepted guests");
        Check(ServiceCondition.Evaluate(true, true, 5, 3) == ServiceLoadState.Inactive, "Unstaffed service opened");
        Check(ServiceCondition.Evaluate(true, false, 0, 3) == ServiceLoadState.Normal, "Phantom overload on restart");
        Check(ServiceCondition.Evaluate(true, false, 4, 3) == ServiceLoadState.Overloaded, "Lost existing queue");
        var pause = new ResortSimulationPause();
        float speed = Time.timeScale;
        try
        {
            Time.timeScale = 0.5f;
            pause.Hold();
            pause.Hold();
            Check(!pause.TryResume(true, false, false), "Resumed in background");
            Check(!pause.TryResume(false, true, false), "Resumed before snapshot");
            Check(!pause.TryResume(false, false, true), "Resumed behind summary");
            Check(Time.timeScale == 0f, "Guest wait clock running");
            Check(pause.TryResume(false, false, false) && Time.timeScale == 0.5f, "Failed to restore speed");
            Time.timeScale = 0f;
            pause.Hold();
            pause.Release();
            Check(Time.timeScale == 0f, "Overrode another pause");
        }
        finally
        {
            Time.timeScale = speed;
        }
        Debug.Log("AfterRestart passed");
    }
}

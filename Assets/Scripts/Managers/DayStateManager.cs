
using System;
using UnityEngine;

public enum DayPhase
{
    Active,
    Passive
}

public class DayStateManager : MonoBehaviour
{
    public static DayStateManager Instance { get; private set; }

    public DayPhase CurrentPhase { get; private set; }
    public int CurrentDay { get; private set; }

    public bool IsActivePhase => CurrentPhase == DayPhase.Active;
    public bool IsPassivePhase => CurrentPhase == DayPhase.Passive;
    private ApiClient apiClient;
    public bool CanPlay => apiClient == null || apiClient.IsPlayerLoaded;

    public event Action<DayPhase> OnPhaseChanged;
    public event Action<int> OnDayChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        apiClient = FindFirstObjectByType<ApiClient>();
        CurrentDay = 1;
        StartActivePhase();
    }

    // SCRUM-132: Load current day from MariaDB.
    public void LoadFromServer(int day)
    {
        if (day < 1)
        {
            Debug.LogError(
                "DayStateManager: Invalid server day."
            );
            return;
        }

        CurrentDay = day;

        // For now, the saved day starts in Active Phase.
        StartActivePhase();

        Debug.Log(
            $"DayStateManager: Loaded from server. Day={CurrentDay}"
        );
    }

    private void StartActivePhase()
    {
        CurrentPhase = DayPhase.Active;

        Debug.Log($"Day {CurrentDay}: Active Phase started!");

        OnDayChanged?.Invoke(CurrentDay);
        OnPhaseChanged?.Invoke(CurrentPhase);
    }

    [ContextMenu("Test Passive Phase")]
    public void StartPassivePhase()
    {
        if (!IsActivePhase || !CanPlay)
        {
            Debug.LogWarning("Cannot start Passive Phase!");
            return;
        }

        CurrentPhase = DayPhase.Passive;

        Debug.Log($"Day {CurrentDay}: Passive Phase started!");

        OnPhaseChanged?.Invoke(CurrentPhase);
    }

    [ContextMenu("Test Next Day")]
    public void StartNextDay()
    {
        if (!IsPassivePhase || !CanPlay || (apiClient != null && apiClient.HasPendingWave))
        {
            Debug.LogWarning(
                "Cannot start next day during Active Phase!"
            );
            return;
        }

        if (CurrentDay == int.MaxValue)
        {
            Debug.LogError("Maximum day reached.");
            return;
        }

        if (apiClient != null)
            apiClient.StartNextDay(CurrentDay, LoadFromServer);
        else
            LoadFromServer(CurrentDay + 1);
    }
}

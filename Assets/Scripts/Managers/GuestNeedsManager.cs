using System;
using System.Collections.Generic;
using UnityEngine;

public class GuestNeedsManager : MonoBehaviour
{
    public static GuestNeedsManager Instance { get; private set; }

    [Header("Unlocked Needs")]
    [Tooltip("Needs unlocked by buildings. Area assignments take precedence.")]
    [SerializeField]
    private List<GuestNeedType> unlockedNeedTypes = new();

    [Header("Need Status")]
    [Tooltip("Need becomes a bottleneck when MORE than this many units are waiting.")]
    [SerializeField, Min(0)] private int bottleneckThreshold = 4;

    [Tooltip("Seconds the queue must stay over/under the threshold before the status changes.")]
    [SerializeField, Min(0f)] private float bottleneckHysteresis = 3f;

    [Header("Wave Needs")]
    [SerializeField]
    private List<GuestNeed> needs = new();

    private readonly List<GuestNeedType> activeNeedTypes = new();
    private readonly Dictionary<GuestNeedType, float> areaGenerationWeights = new();
    private ResortArea[] resortAreas = Array.Empty<ResortArea>();
    private WaveManager waveManager;

    public IReadOnlyList<GuestNeed> Needs => needs;

    public IReadOnlyList<GuestNeedType> UnlockedNeedTypes
        => activeNeedTypes;

    public event Action<GuestNeed> OnDemandAdded;
    public event Action<GuestNeed> OnNeedStatusChanged;
    public event Action OnNeedsReset;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        resortAreas = FindObjectsByType<ResortArea>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        foreach (ResortArea area in resortAreas)
        {
            area.OnStateChanged += HandleAreaStateChanged;
        }

        RefreshActiveNeeds();
        CreateNeeds();
    }

    private void Start()
    {
        // All active areas have initialized their starting state by now.
        RefreshActiveNeeds();

        waveManager = WaveManager.Instance;

        if (waveManager != null)
        {
            waveManager.OnWaveStarted += HandleWaveStarted;
        }
        else
        {
            Debug.LogError("GuestNeedsManager: WaveManager not found!");
        }
    }

    private void HandleAreaStateChanged(AreaState state)
    {
        if (state == AreaState.Unlocked)
        {
            RefreshActiveNeeds();
        }
    }

    private void RefreshActiveNeeds()
    {
        activeNeedTypes.Clear();
        areaGenerationWeights.Clear();

        HashSet<GuestNeedType> areaNeedTypes = new();

        foreach (ResortArea area in resortAreas)
        {
            if (area == null)
                continue;

            foreach (ResortArea.GuestNeedEntry entry in area.GuestNeeds)
            {
                if (entry == null)
                    continue;

                GuestNeedType needType = entry.NeedType;
                areaNeedTypes.Add(needType);

                if (area.CurrentState != AreaState.Unlocked)
                    continue;

                float weight = entry.GenerationWeight;
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f)
                {
                    weight = 0f;
                }

                if (areaGenerationWeights.TryGetValue(needType, out float existingWeight))
                {
                    areaGenerationWeights[needType] = Mathf.Max(existingWeight, weight);
                }
                else
                {
                    areaGenerationWeights.Add(needType, weight);
                    activeNeedTypes.Add(needType);
                }
            }
        }

        foreach (GuestNeedType needType in unlockedNeedTypes)
        {
            if (!areaNeedTypes.Contains(needType) &&
                !activeNeedTypes.Contains(needType))
            {
                activeNeedTypes.Add(needType);
            }
        }
    }

    public IReadOnlyList<(GuestNeedType NeedType, float Weight)> CreateGenerationPool()
    {
        List<(GuestNeedType NeedType, float Weight)> pool =
            new(activeNeedTypes.Count);

        foreach (GuestNeedType needType in activeNeedTypes)
        {
            float weight = areaGenerationWeights.TryGetValue(needType, out float areaWeight)
                ? areaWeight
                : 1f;

            if (weight > 0f)
            {
                pool.Add((needType, weight));
            }
        }

        return pool;
    }

    private void CreateNeeds()
    {
        needs.Clear();

        GuestNeedType[] needTypes =
            (GuestNeedType[])Enum.GetValues(typeof(GuestNeedType));

        foreach (GuestNeedType needType in needTypes)
        {
            GuestNeed need = new GuestNeed(needType);

            // Set the starting status silently (no event).
            need.UpdateStatus(
                IsUnlocked(needType),
                Time.time,
                bottleneckThreshold,
                bottleneckHysteresis
            );

            needs.Add(need);
        }
    }

    private void Update()
    {
        if (Time.timeScale == 0f) return;
        foreach (GuestNeed need in needs)
        {
            bool changed = need.UpdateStatus(
                IsUnlocked(need.Type),
                Time.time,
                bottleneckThreshold,
                bottleneckHysteresis
            );

            if (changed)
            {
                Debug.Log(
                    $"{need.Type.ToDisplayName()} status: {need.Status} " +
                    $"(waiting {need.WaitingCount})"
                );

                OnNeedStatusChanged?.Invoke(need);
            }
        }
    }

    public GuestNeedStatus GetStatus(GuestNeedType type)
    {
        return GetNeed(type).Status;
    }

    public GuestNeed GetNeed(GuestNeedType type)
    {
        return needs.Find(need => need.Type == type);
    }

    public bool IsUnlocked(GuestNeedType type)
    {
        return activeNeedTypes.Contains(type);
    }

    public void UnlockNeed(GuestNeedType type)
    {
        if (unlockedNeedTypes.Contains(type))
        {
            return;
        }

        bool wasUnlocked = IsUnlocked(type);
        unlockedNeedTypes.Add(type);
        RefreshActiveNeeds();

        if (!wasUnlocked && IsUnlocked(type))
        {
            Debug.Log($"{type.ToDisplayName()} need unlocked!");
        }
    }

    // Tourist spawned with this need: counts as demand, but the unit
    // only joins the building queue when the tourist arrives.
    public void ReserveDemand(GuestNeedType type, int units)
    {
        if (!IsUnlocked(type))
        {
            Debug.LogWarning(
                $"Cannot add demand for locked need: {type.ToDisplayName()}"
            );
            return;
        }

        GuestNeed need = GetNeed(type);
        need.ReserveDemand(units);

        OnDemandAdded?.Invoke(need);
    }

    // Tourist arrived at a building: joins its queue. The ticket
    // tells the tourist when it has been served.
    public GuestServiceTicket RequestService(GuestNeedType type)
    {
        if (!IsUnlocked(type))
        {
            return null;
        }

        GuestNeed need = GetNeed(type);
        int demandBefore = need.TotalDemand;

        GuestServiceTicket ticket = need.ArriveForService(Time.time);

        if (need.TotalDemand != demandBefore)
        {
            OnDemandAdded?.Invoke(need);
        }

        return ticket;
    }

    // Tourist will never get this need served (no reachable
    // building, tourist removed).
    public void AbandonDemand(GuestNeedType type)
    {
        GetNeed(type)?.AbandonReserved();
    }

    // Waiting tourist gave up.
    public bool CancelService(GuestServiceTicket ticket)
    {
        return ticket != null && GetNeed(ticket.NeedType).CancelWaiting(ticket);
    }

    // Demand that is already waiting at the building (test helper).
    public void AddDemand(GuestNeedType type, int units)
    {
        if (!IsUnlocked(type))
        {
            Debug.LogWarning(
                $"Cannot add demand for locked need: {type.ToDisplayName()}"
            );
            return;
        }

        GuestNeed need = GetNeed(type);
        need.AddDemand(units, Time.time);

        OnDemandAdded?.Invoke(need);
    }

    private void HandleWaveStarted(int waveNumber)
    {
        foreach (GuestNeed need in needs)
        {
            need.ResetForNewWave();
        }

        Debug.Log($"Wave {waveNumber}: Guest needs reset.");

        OnNeedsReset?.Invoke();
    }

    private void OnDestroy()
    {
        foreach (ResortArea area in resortAreas)
        {
            if (area != null)
            {
                area.OnStateChanged -= HandleAreaStateChanged;
            }
        }

        if (waveManager != null)
        {
            waveManager.OnWaveStarted -= HandleWaveStarted;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    [ContextMenu("Test / Log Needs")]
    private void TestLogNeeds()
    {
        foreach (GuestNeed need in needs)
        {
            Debug.Log(need.ToString());
        }
    }

    [ContextMenu("Test / Add 5 Demand To Unlocked Needs")]
    private void TestAddDemand()
    {
        foreach (GuestNeedType needType in activeNeedTypes)
        {
            AddDemand(needType, 5);
        }

        TestLogNeeds();
    }

    [ContextMenu("Test / Serve 3 Units Per Need")]
    private void TestServeUnits()
    {
        foreach (GuestNeed need in needs)
        {
            for (int i = 0; i < 3; i++)
            {
                if (!need.TryStartService(Time.time))
                {
                    break;
                }

                need.CompleteService();
            }

            Debug.Log(need.ToString());
        }

        TestLogNeeds();
    }
}
using System;
using UnityEngine;

public class BuildingRepair : MonoBehaviour
{
    [Header("Backend")]
    [SerializeField] private string buildingKey = "hotel_01";

    [Header("Versions")]
    [SerializeField] private GameObject ruinsVersion;
    [SerializeField] private GameObject repairedVersion;
    [SerializeField] private GameObject hideWhileRuined;

    [Header("Repair (UI display; server sets actual costs)")]
    [SerializeField, Min(0)] private int repairCost = 100;
    [SerializeField, Min(0)] private int xpReward = 100;
    [SerializeField] private bool isRepaired;

    [Header("Repair Timer")]
    [SerializeField, Min(0f)] private float repairDuration = 30f;
    [Header("Runtime")]
    [SerializeField] private bool isRepairing;
    [SerializeField, Min(0f)] private float repairRemainingTime;
    [SerializeField, Min(0f)] private float repairTotalDuration;

    [Header("Gem Skip Settings")]
    [SerializeField, Min(0.1f)] private float secondsPerGem = 10f;

    private PlayerCoinsManager coinsManager;
    private ResortProgressionManager progressionManager;
    private BuildingLevelRequirements levelRequirements;
    private ResortUnlockManager unlockManager;
    private ApiClient apiClient;
    private bool hasServerState;
    private BuildingActionRules repairRules;
    private bool requestPending;
    private float nextRefresh;
    private const float RefreshInterval = 5f;

    public string BuildingKey => buildingKey;
    public int RepairCost => repairRules?.cost ?? repairCost;
    public int XPReward => repairRules?.xp_reward ?? xpReward;
    public bool IsRepaired => isRepaired;
    public bool IsRepairing => isRepairing;
    public float RepairDuration => repairRules?.duration_seconds ?? repairDuration;
    public float RepairRemainingTime => isRepairing ? Mathf.Max(0f, repairRemainingTime) : 0f;
    public float RepairTotalDuration => isRepairing ? repairTotalDuration : 0f;
    public float RepairProgress => !isRepairing ? 0f :
        repairTotalDuration <= 0f ? 1f : Mathf.Clamp01(1f - repairRemainingTime / repairTotalDuration);
    public float SecondsPerGem => repairRules?.seconds_per_gem ?? secondsPerGem;
    public int SkipRepairGemCost => isRepairing ? CalculateGemCost(RepairRemainingTime) : 0;
    public int MinimumRequiredResortLevel =>
        repairRules?.required_resort_level ?? (levelRequirements != null ? levelRequirements.MinimumRepairResortLevel : 1);
    public bool MeetsResortLevelRequirement => MinimumRequiredResortLevel <= 1 ||
        (progressionManager != null && progressionManager.CurrentLevel >= MinimumRequiredResortLevel);
    public int MinimumRequiredCompletedWaves =>
        repairRules?.required_completed_waves ?? (levelRequirements != null ? levelRequirements.MinimumRepairCompletedWaves : 0);
    public int CompletedWaves
    {
        get
        {
            if (unlockManager == null) unlockManager = FindFirstObjectByType<ResortUnlockManager>();
            return unlockManager != null ? unlockManager.LastCompletedWave : 0;
        }
    }
    public bool MeetsWaveRequirement => MinimumRequiredCompletedWaves <= 0 || CompletedWaves >= MinimumRequiredCompletedWaves;
    public bool CanRepair => hasServerState && repairRules != null && !requestPending && !isRepaired && !isRepairing &&
        isActiveAndEnabled && MeetsResortLevelRequirement && MeetsWaveRequirement;
    public bool CanAfford => CanRepair && coinsManager != null && coinsManager.CurrentCoins >= RepairCost;
    public string BuildingName => repairedVersion != null ? repairedVersion.name : name;
    public WorkerAssignment RepairedWorkerAssignment
    {
        get
        {
            WorkerAssignment assignment = repairedVersion != null
                ? repairedVersion.GetComponentInChildren<WorkerAssignment>(true) : null;
            return assignment != null ? assignment : GetComponentInParent<WorkerAssignment>();
        }
    }

    public event Action<BuildingRepair> OnRepaired;
    public event Action<BuildingRepair> OnRepairStarted;
    public event Action<BuildingRepair> OnRepairTimerChanged;
    public event Action<BuildingRepair> OnRepairCompleted;

    private void Awake()
    {
        coinsManager = FindFirstObjectByType<PlayerCoinsManager>();
        progressionManager = FindFirstObjectByType<ResortProgressionManager>();
        levelRequirements = GetComponent<BuildingLevelRequirements>();
        unlockManager = FindFirstObjectByType<ResortUnlockManager>();
        apiClient = FindFirstObjectByType<ApiClient>();
        isRepairing = false;
        repairRemainingTime = repairTotalDuration = 0f;
        hasServerState = false;
        requestPending = false;
        secondsPerGem = Mathf.Max(0.1f, secondsPerGem);
        ApplyVersion();
    }

    private void OnValidate()
    {
        repairCost = Mathf.Max(0, repairCost);
        xpReward = Mathf.Max(0, xpReward);
        repairDuration = Mathf.Max(0f, repairDuration);
        secondsPerGem = Mathf.Max(0.1f, secondsPerGem);
    }

    private void Update()
    {
        if (!isRepairing) return;
        if (repairRemainingTime > 0f)
        {
            repairRemainingTime = Mathf.Max(0f, repairRemainingTime - Time.unscaledDeltaTime);
            OnRepairTimerChanged?.Invoke(this);
        }
        // Never complete repairs locally. Server awards the XP.
        if (repairRemainingTime <= 0f && Time.unscaledTime >= nextRefresh && !requestPending)
        {
            nextRefresh = Time.unscaledTime + RefreshInterval;
            apiClient?.RefreshPlayer();
        }
    }

    public int CalculateGemCost(float secondsToSkip)
    {
        if (secondsToSkip <= 0f) return 0;
        double gems = Math.Ceiling(secondsToSkip / Mathf.Max(0.1f, SecondsPerGem));
        return gems >= int.MaxValue ? int.MaxValue : (int)gems;
    }

    public bool TryRepair()
    {
        if (!CanRepair || apiClient == null)
        {
            Debug.LogWarning($"{name}: Repair not available or backend not ready.", this);
            return false;
        }
        requestPending = true;
        apiClient.RequestBuildingRepair(buildingKey,
            result =>
            {
                requestPending = false;
                if (result == null || result.status != "ok" || result.building_key != buildingKey ||
                    result.coins_remaining < 0 || result.duration_seconds < 0)
                {
                    apiClient.RefreshPlayer();
                    return;
                }
                coinsManager?.LoadFromServer(result.coins_remaining);
                isRepairing = true;
                repairRemainingTime = repairTotalDuration = result.duration_seconds;
                nextRefresh = Time.unscaledTime + RefreshInterval;
                ApplyVersion();
                OnRepairStarted?.Invoke(this);
                OnRepairTimerChanged?.Invoke(this);
                Debug.Log($"{name}: Server approved repair, {result.duration_seconds}s.", this);
            },
            error =>
            {
                requestPending = false;
                Debug.LogWarning($"{name}: Repair failed: {error}", this);
                apiClient.RefreshPlayer();
            });
        return true;
    }

    public bool TrySkipRepairWithGems(PlayerGemsManager gemsManager)
    {
        if (!hasServerState || !isRepairing || isRepaired || requestPending ||
            !isActiveAndEnabled || apiClient == null || gemsManager == null) return false;
        if (repairRemainingTime <= 0f)
        {
            apiClient.RefreshPlayer();
            return false;
        }
        requestPending = true;
        apiClient.RequestBuildingRepairSkip(buildingKey,
            result =>
            {
                requestPending = false;
                if (result == null || result.status != "ok" || result.building_key != buildingKey ||
                    result.gems_spent < 0 || result.gems_remaining < 0)
                {
                    apiClient.RefreshPlayer();
                    return;
                }
                gemsManager.LoadFromServer(result.gems_remaining);
                apiClient.RefreshPlayer();
                Debug.Log($"{name}: Server approved repair skip for {result.gems_spent} Gems.", this);
            },
            error =>
            {
                requestPending = false;
                Debug.LogWarning($"{name}: Repair skip failed: {error}", this);
                apiClient.RefreshPlayer();
            });
        return true;
    }

    public void LoadFromServer(PlayerBuildingData data)
    {
        if (data == null || data.building_key != buildingKey) return;
        if (data.repair_status != "completed" && data.repair_status != "not_started" && data.repair_status != "in_progress")
        {
            Debug.LogError($"{name}: Invalid repair status: {data.repair_status}", this);
            return;
        }
        bool wasRepaired = isRepaired;
        bool wasRepairing = isRepairing;
        isRepaired = data.repair_status == "completed";
        isRepairing = data.repair_status == "in_progress" && data.is_repairing;
        repairRules = data.repair_rules;
        hasServerState = true;
        repairRemainingTime = isRepairing ? Mathf.Max(0f, data.repair_remaining_seconds) : 0f;
        repairTotalDuration = isRepairing ? Mathf.Max(repairRemainingTime, RepairDuration) : 0f;
        nextRefresh = Time.unscaledTime + RefreshInterval;
        ApplyVersion();
        OnRepairTimerChanged?.Invoke(this);
        if (!wasRepaired && isRepaired) OnRepaired?.Invoke(this);
        if (wasRepairing && !isRepairing && isRepaired) OnRepairCompleted?.Invoke(this);
        Debug.Log($"{name}: Repair loaded. Status={data.repair_status}, Remaining={repairRemainingTime:0}s", this);
    }

    private void ApplyVersion()
    {
        if (ruinsVersion != null) ruinsVersion.SetActive(!isRepaired);
        if (repairedVersion != null) repairedVersion.SetActive(isRepaired);
        if (hideWhileRuined != null) hideWhileRuined.SetActive(isRepaired);
    }

    [ContextMenu("Test / Repair")]
    private void TestRepair()
    {
        if (Application.isPlaying) TryRepair();
    }

    [ContextMenu("Test / Show Repair Gem Cost")]
    private void TestShowRepairGemCost()
    {
        Debug.Log($"{name}: Remaining={RepairRemainingTime:0}s, Estimated Gems={SkipRepairGemCost}", this);
    }
}

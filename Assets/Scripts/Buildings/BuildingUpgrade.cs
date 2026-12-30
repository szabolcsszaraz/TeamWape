
using System;
using System.Collections.Generic;
using UnityEngine;

public class BuildingUpgrade : MonoBehaviour
{
    [Serializable]
    private class UpgradeLevel
    {
        [Tooltip("Model shown at this level.")]
        public GameObject version;

        [Tooltip("Extra scenery visible from this level onward while repaired.")]
        public GameObject additions;

        [Min(0)] public int cost;
        [Min(0)] public int xpReward;

        [Header("Building Statistics")]
        [Min(1)] public int capacity = 3;
        [Range(1, 5)] public int qualityStars = 2;
        [Min(0.1f)] public float serviceTime = 12f;

        [Header("Upgrade Timer")]
        [Min(0f)] public float upgradeDuration = 30f;
    }

    [Header("Backend")]
    [SerializeField]
    private string buildingKey = "hotel_01";

    [Header("Levels (first = starting level)")]
    [SerializeField]
    private List<UpgradeLevel> levels = new();

    [Header("State")]
    [SerializeField, Min(1)]
    private int currentLevel = 1;

    [Header("Upgrade Timer State (Runtime)")]
    [SerializeField]
    private bool isUpgrading;

    [SerializeField, Min(0f)]
    private float upgradeRemainingTime;

    [SerializeField, Min(0f)]
    private float upgradeTotalDuration;

    [Header("Gem Skip Settings")]
    [SerializeField, Min(0.1f)]
    private float secondsPerGem = 10f;

    private PlayerCoinsManager coinsManager;
    private ResortProgressionManager progressionManager;
    private BuildingRepair buildingRepair;
    private ServiceBuilding serviceBuilding;
    private BuildingLevelRequirements levelRequirements;
    private ApiClient apiClient;

    private bool hasServerState;
    private BuildingActionRules nextUpgradeRules;
    private bool upgradeRequestPending;
    private bool skipRequestPending;

    private float nextServerRefreshTime;

    private const float ServerRefreshInterval = 5f;

    public string BuildingKey => buildingKey;

    public int CurrentLevel => currentLevel;
    public int MaxLevel => levels.Count;
    public bool IsUpgrading => isUpgrading;

    public float UpgradeRemainingTime =>
        isUpgrading
            ? Mathf.Max(0f, upgradeRemainingTime)
            : 0f;

    public float UpgradeTotalDuration =>
        isUpgrading ? upgradeTotalDuration : 0f;

    public float UpgradeProgress
    {
        get
        {
            if (!isUpgrading)
                return 0f;

            if (upgradeTotalDuration <= 0f)
                return 1f;

            return Mathf.Clamp01(
                1f - upgradeRemainingTime / upgradeTotalDuration
            );
        }
    }

    public int UpgradingToLevel =>
        isUpgrading
            ? Mathf.Min(currentLevel + 1, MaxLevel)
            : currentLevel;

    public int SkipUpgradeGemCost =>
        isUpgrading
            ? CalculateGemCost(UpgradeRemainingTime)
            : 0;

    public float SecondsPerGem => nextUpgradeRules?.seconds_per_gem ?? secondsPerGem;

    public int MinimumRequiredResortLevel =>
        nextUpgradeRules?.required_resort_level ?? (levelRequirements != null
            ? levelRequirements.GetMinimumUpgradeResortLevel(
                currentLevel + 1
            )
            : 1);

    public bool MeetsResortLevelRequirement =>
        MinimumRequiredResortLevel <= 1 ||
        (
            progressionManager != null &&
            progressionManager.CurrentLevel >=
                MinimumRequiredResortLevel
        );

    public bool CanUpgrade =>
        hasServerState &&
        nextUpgradeRules != null &&
        !upgradeRequestPending &&
        !skipRequestPending &&
        !isUpgrading &&
        currentLevel < MaxLevel &&
        (buildingRepair == null || buildingRepair.IsRepaired);

    public int NextLevelCost =>
        CanUpgrade ? nextUpgradeRules.cost : 0;

    public int NextLevelXP =>
        CanUpgrade ? nextUpgradeRules.xp_reward : 0;

    public int NextLevelCapacity =>
        CanUpgrade ? levels[currentLevel].capacity : 0;

    public float NextLevelUpgradeDuration =>
        CanUpgrade ? nextUpgradeRules.duration_seconds : 0f;

    public bool CanAfford =>
        CanUpgrade &&
        MeetsResortLevelRequirement &&
        coinsManager != null &&
        coinsManager.CurrentCoins >= NextLevelCost;

    public event Action<BuildingUpgrade, int> OnUpgraded;
    public event Action<BuildingUpgrade> OnUpgradeStarted;
    public event Action<BuildingUpgrade> OnUpgradeTimerChanged;
    public event Action<BuildingUpgrade> OnUpgradeCompleted;

    private void Awake()
    {
        coinsManager =
            FindFirstObjectByType<PlayerCoinsManager>();

        progressionManager =
            FindFirstObjectByType<ResortProgressionManager>();

        apiClient =
            FindFirstObjectByType<ApiClient>();

        buildingRepair = GetComponent<BuildingRepair>();
        serviceBuilding = GetComponent<ServiceBuilding>();

        levelRequirements =
            GetComponent<BuildingLevelRequirements>();

        if (serviceBuilding == null)
        {
            serviceBuilding =
                GetComponentInChildren<ServiceBuilding>(true);
        }

        currentLevel = Mathf.Clamp(
            currentLevel,
            1,
            Mathf.Max(1, MaxLevel)
        );

        secondsPerGem = Mathf.Max(0.1f, secondsPerGem);

        isUpgrading = false;
        upgradeRemainingTime = 0f;
        upgradeTotalDuration = 0f;

        // Furniture is visible for scene editing. Hide it until the level is applied.
        foreach (var level in levels)
            if (level.additions != null) level.additions.SetActive(false);

        hasServerState = false;
        upgradeRequestPending = false;
        skipRequestPending = false;

        nextServerRefreshTime = 0f;
    }

    private void OnValidate()
    {
        secondsPerGem = Mathf.Max(0.1f, secondsPerGem);
    }

    private void Start()
    {
        if (buildingRepair == null || buildingRepair.IsRepaired)
        {
            ApplyVersion();
            ApplyLevelStats();
        }

        if (buildingRepair != null)
        {
            buildingRepair.OnRepaired += HandleRepaired;
        }
    }

    private void Update()
    {
        if (!isUpgrading)
            return;

        if (upgradeRemainingTime > 0f)
        {
            upgradeRemainingTime = Mathf.Max(
                0f,
                upgradeRemainingTime - Time.unscaledDeltaTime
            );

            OnUpgradeTimerChanged?.Invoke(this);
        }

        // Server controls completion.
        if (
            upgradeRemainingTime <= 0f &&
            Time.unscaledTime >= nextServerRefreshTime &&
            !skipRequestPending &&
            !upgradeRequestPending
        )
        {
            nextServerRefreshTime =
                Time.unscaledTime + ServerRefreshInterval;

            apiClient?.RefreshPlayer();
        }
    }

    private void OnDestroy()
    {
        if (buildingRepair != null)
        {
            buildingRepair.OnRepaired -= HandleRepaired;
        }
    }

    public int CalculateGemCost(float secondsToSkip)
    {
        if (secondsToSkip <= 0f)
            return 0;

        double requiredGems = Math.Ceiling(
            secondsToSkip / Mathf.Max(0.1f, SecondsPerGem)
        );

        return requiredGems >= int.MaxValue
            ? int.MaxValue
            : (int)requiredGems;
    }

    public bool TryUpgrade()
    {
        if (!hasServerState)
        {
            Debug.LogWarning(
                $"{name}: Waiting for server building data.",
                this
            );

            return false;
        }

        if (upgradeRequestPending || skipRequestPending)
        {
            Debug.LogWarning(
                $"{name}: Another request is in progress.",
                this
            );

            return false;
        }

        if (!CanUpgrade)
        {
            Debug.LogWarning(
                $"{name}: Upgrade unavailable.",
                this
            );

            return false;
        }

        if (!MeetsResortLevelRequirement)
        {
            Debug.LogWarning(
                $"{name}: Requires Resort Level " +
                MinimumRequiredResortLevel,
                this
            );

            return false;
        }

        if (apiClient == null || coinsManager == null)
        {
            Debug.LogError(
                $"{name}: ApiClient or CoinsManager missing.",
                this
            );

            return false;
        }

        if (string.IsNullOrWhiteSpace(buildingKey))
        {
            Debug.LogError(
                $"{name}: Building key is missing.",
                this
            );

            return false;
        }

        upgradeRequestPending = true;

        Debug.Log(
            $"{name}: Sending upgrade request for {buildingKey}...",
            this
        );

        apiClient.RequestBuildingUpgrade(
            buildingKey,
            HandleUpgradeSuccess,
            HandleUpgradeError
        );

        return true;
    }

    private void HandleUpgradeSuccess(
        BuildingUpgradeResponse response
    )
    {
        upgradeRequestPending = false;

        if (
            response == null ||
            response.building_key != buildingKey ||
            response.current_level != currentLevel ||
            response.target_level != currentLevel + 1
        )
        {
            Debug.LogError(
                $"{name}: Unexpected upgrade response.",
                this
            );

            apiClient?.RefreshPlayer();
            return;
        }

        // Coins were deducted by the backend.
        coinsManager?.LoadFromServer(
            response.coins_remaining
        );

        isUpgrading = true;

        upgradeTotalDuration = Mathf.Max(
            0f,
            response.duration_seconds
        );

        upgradeRemainingTime = upgradeTotalDuration;

        nextServerRefreshTime =
            Time.unscaledTime + ServerRefreshInterval;

        Debug.Log(
            $"{name}: Server approved upgrade " +
            $"{currentLevel} -> {response.target_level}. " +
            $"Coins: {response.coins_remaining}, " +
            $"Duration: {response.duration_seconds}s.",
            this
        );

        OnUpgradeStarted?.Invoke(this);
        OnUpgradeTimerChanged?.Invoke(this);
    }

    private void HandleUpgradeError(string error)
    {
        upgradeRequestPending = false;

        Debug.LogWarning(
            $"{name}: Upgrade rejected: {error}",
            this
        );

        apiClient?.RefreshPlayer();
    }

    public bool TrySkipUpgradeWithGems(
        PlayerGemsManager gemsManager
    )
    {
        if (!hasServerState || !isUpgrading)
        {
            Debug.LogWarning(
                $"{name}: No active server upgrade.",
                this
            );

            return false;
        }

        if (skipRequestPending || upgradeRequestPending)
        {
            Debug.LogWarning(
                $"{name}: Another request is in progress.",
                this
            );

            return false;
        }

        if (!isActiveAndEnabled)
            return false;

        if (apiClient == null || gemsManager == null)
        {
            Debug.LogError(
                $"{name}: ApiClient or GemsManager missing.",
                this
            );

            return false;
        }

        if (UpgradeRemainingTime <= 0f)
        {
            apiClient.RefreshPlayer();
            return false;
        }

        skipRequestPending = true;

        Debug.Log(
            $"{name}: Sending Gem Skip for {buildingKey}...",
            this
        );

        apiClient.RequestBuildingSkip(
            buildingKey,
            response =>
            {
                skipRequestPending = false;

                // Gems were deducted by the backend.
                gemsManager.LoadFromServer(
                    response.gems_remaining
                );

                // Reload building level and XP from server.
                apiClient.RefreshPlayer();

                Debug.Log(
                    $"{name}: Gem Skip approved. " +
                    $"Spent {response.gems_spent} Gems.",
                    this
                );
            },
            error =>
            {
                skipRequestPending = false;

                Debug.LogWarning(
                    $"{name}: Gem Skip rejected: {error}",
                    this
                );

                apiClient.RefreshPlayer();
            }
        );

        return true;
    }

    public void LoadFromServer(PlayerBuildingData data)
    {
        if (data == null)
        {
            Debug.LogError(
                $"{name}: Null server building data.",
                this
            );

            return;
        }

        if (data.building_key != buildingKey)
        {
            Debug.LogError(
                $"{name}: Wrong building key: " +
                data.building_key,
                this
            );

            return;
        }

        if (
            data.current_level < 1 ||
            data.current_level > MaxLevel
        )
        {
            Debug.LogError(
                $"{name}: Invalid server level: " +
                data.current_level,
                this
            );

            return;
        }

        if (
            data.is_upgrading &&
            data.current_level >= MaxLevel
        )
        {
            Debug.LogError(
                $"{name}: Upgrade beyond maximum level.",
                this
            );

            return;
        }

        bool wasUpgrading = isUpgrading;
        int previousLevel = currentLevel;

        currentLevel = data.current_level;
        isUpgrading = data.is_upgrading;
        nextUpgradeRules = data.next_upgrade_rules;
        hasServerState = true;

        if (!isUpgrading)
        {
            skipRequestPending = false;
        }

        upgradeRemainingTime = isUpgrading
            ? Mathf.Max(0f, data.upgrade_remaining_seconds)
            : 0f;

        upgradeTotalDuration = 0f;

        if (isUpgrading)
        {
            upgradeTotalDuration = Mathf.Max(
                upgradeRemainingTime,
                nextUpgradeRules?.duration_seconds ?? levels[currentLevel].upgradeDuration
            );

            nextServerRefreshTime =
                Time.unscaledTime + ServerRefreshInterval;
        }

        ApplyVersion();
        if (buildingRepair == null || buildingRepair.IsRepaired)
            ApplyLevelStats();

        if (currentLevel != previousLevel)
        {
            OnUpgraded?.Invoke(this, currentLevel);
        }

        OnUpgradeTimerChanged?.Invoke(this);

        if (wasUpgrading && !isUpgrading)
        {
            OnUpgradeCompleted?.Invoke(this);
        }

        Debug.Log(
            $"{name}: Loaded from server. " +
            $"Key={buildingKey}, " +
            $"Level={currentLevel}, " +
            $"Upgrading={isUpgrading}, " +
            $"Remaining={upgradeRemainingTime:0}s",
            this
        );
    }

    private void HandleRepaired(BuildingRepair repair)
    {
        ApplyVersion();
        ApplyLevelStats();
    }

    private void ApplyVersion()
    {
        // Stat-only levels keep the latest available model.
        int unlocked = buildingRepair != null && !buildingRepair.IsRepaired ? -1 : currentLevel - 1;
        int visible = unlocked;
        while (visible >= 0 && levels[visible].version == null)
            visible--;

        for (int i = 0; i < levels.Count; i++)
        {
            if (levels[i].additions != null)
                levels[i].additions.SetActive(i <= unlocked);

            if (levels[i].version != null)
            {
                levels[i].version.SetActive(
                    i == visible
                );
            }
        }
    }

    private void ApplyLevelStats()
    {
        if (serviceBuilding == null || levels.Count == 0)
            return;

        UpgradeLevel level = levels[currentLevel - 1];

        serviceBuilding.ApplyUpgradeStats(
            level.capacity,
            level.qualityStars,
            level.serviceTime
        );

        Debug.Log(
            $"{name}: Level {currentLevel}, " +
            $"Capacity: {level.capacity}, " +
            $"Quality: {level.qualityStars}, " +
            $"Service time: {level.serviceTime}s",
            this
        );
    }

    [ContextMenu("Test / Upgrade")]
    private void TestUpgrade()
    {
        TryUpgrade();
    }

    [ContextMenu("Test / Show Upgrade Gem Cost")]
    private void TestShowUpgradeGemCost()
    {
        if (!isUpgrading)
        {
            Debug.Log(
                $"{name}: No active upgrade.",
                this
            );

            return;
        }

        Debug.Log(
            $"{name}: Remaining: " +
            $"{UpgradeRemainingTime:0.0}s, " +
            $"Estimated Gems: {SkipUpgradeGemCost}",
            this
        );
    }
}

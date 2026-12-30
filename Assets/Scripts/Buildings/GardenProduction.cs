using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class GardenProduction : MonoBehaviour
{
    [SerializeField] private GardenProductionConfig configuration;
    [SerializeField] private string buildingKey;

    [Serializable]
    private struct HarvestDisplay
    {
        public IngredientType ingredient;
        public GameObject group;
    }

    [SerializeField] private HarvestDisplay[] harvestDisplays = Array.Empty<HarvestDisplay>();

    private void LateUpdate()
    {
        SetHarvestDisplay(CanCollect ? CurrentRecipe.Ingredient : null);
    }

    private void OnDisable()
    {
        SetHarvestDisplay(null);
    }

    private void SetHarvestDisplay(IngredientType? ready)
    {
        foreach (var display in harvestDisplays)
        {
            bool visible = display.ingredient == ready;
            if (display.group != null && display.group.activeSelf != visible)
                display.group.SetActive(visible);
        }
    }

    [Header("Runtime State")]
    [SerializeField] private int currentLevel = 1;

    [Tooltip("Completed production work measured in seconds at base speed.")]
    [SerializeField] private float elapsedSeconds;

    private readonly List<GardenProductionConfig.Recipe> availableRecipes = new();
    private PlayerCoinsManager coinsManager;
    private ApiClient apiClient;
    private ProductionData serverState;
    private bool requestPending;
    private int recipeIndex;
    private bool upgradeInProgress;

    public string BuildingKey => buildingKey;
    public int CurrentLevel => currentLevel;
    public float SpeedMultiplier { get; private set; } = 1f;

    public GardenProductionConfig.Recipe CurrentRecipe { get; private set; }
    public IReadOnlyList<GardenProductionConfig.Recipe> AvailableRecipes => availableRecipes;

    private GardenProductionConfig.UpgradeLevel LocalUpgrade =>
        configuration != null && currentLevel <= configuration.UpgradeLevels.Count
            ? configuration.UpgradeLevels[currentLevel - 1]
            : null;

    public int? NextUpgradeCost => apiClient != null
        ? (serverState != null && serverState.can_upgrade ? serverState.next_upgrade_cost : (int?)null)
        : LocalUpgrade?.CoinCost;

    public bool CanUpgrade
    {
        get
        {
            int? cost = NextUpgradeCost;
            return isActiveAndEnabled && !upgradeInProgress && !requestPending &&
                (apiClient == null || apiClient.CanSendPlayerAction) &&
                coinsManager != null && cost.HasValue && coinsManager.HasEnoughCoins(cost.Value);
        }
    }

    public float Progress => CurrentRecipe == null
        ? 0f
        : serverState != null
            ? Mathf.Clamp01(1f - RemainingSeconds / serverState.duration_seconds)
            : Mathf.Clamp01(elapsedSeconds / CurrentRecipe.DurationSeconds);

    public float RemainingSeconds => CurrentRecipe == null
        ? 0f
        : serverState != null ? serverState.remaining_seconds
            : Mathf.Max(0f, CurrentRecipe.DurationSeconds - elapsedSeconds) / SpeedMultiplier;

    public bool IsBatchReady => CurrentRecipe != null &&
        (serverState?.production_status == "ready" || RemainingSeconds <= 0f);
    public bool CanCollect => isActiveAndEnabled && !requestPending && IsBatchReady &&
        PlayerIngredientInventory.Instance != null &&
        (apiClient == null || apiClient.CanSendPlayerAction);

    private void Awake()
    {
        currentLevel = 1;
        SpeedMultiplier = 1f;
        elapsedSeconds = 0f;

        if (configuration == null || configuration.Recipes.Count == 0)
        {
            Debug.LogError(
                "GardenProduction: Assign a configuration with at least one recipe.",
                this
            );
            enabled = false;
            return;
        }

        foreach (GardenProductionConfig.Recipe recipe in configuration.Recipes)
        {
            if (recipe == null ||
                !Enum.IsDefined(typeof(IngredientType), recipe.Ingredient) ||
                recipe.DurationSeconds <= 0f ||
                float.IsNaN(recipe.DurationSeconds) ||
                float.IsInfinity(recipe.DurationSeconds) ||
                recipe.YieldAmount <= 0)
            {
                Debug.LogError(
                    "GardenProduction: Every recipe needs a valid ingredient, duration, and yield.",
                    this
                );
                enabled = false;
                return;
            }
        }

        float previousSpeed = 1f;

        foreach (GardenProductionConfig.UpgradeLevel upgrade in configuration.UpgradeLevels)
        {
            if (upgrade == null || upgrade.CoinCost < 0 ||
                float.IsNaN(upgrade.SpeedMultiplier) ||
                float.IsInfinity(upgrade.SpeedMultiplier) ||
                upgrade.SpeedMultiplier < previousSpeed)
            {
                Debug.LogError(
                    "GardenProduction: Each upgrade needs a valid cost and a speed at least as high as the previous level.",
                    this
                );
                enabled = false;
                return;
            }

            previousSpeed = upgrade.SpeedMultiplier;
        }

        RefreshAvailableRecipes();

        if (availableRecipes.Count == 0)
        {
            Debug.LogError(
                "GardenProduction: At least one recipe must be available at level 1.",
                this
            );
            enabled = false;
            return;
        }

        coinsManager = FindFirstObjectByType<PlayerCoinsManager>();
        apiClient = FindFirstObjectByType<ApiClient>();
        if (apiClient == null)
            StartRecipe(0);
    }

    private void Update()
    {
        if (apiClient != null)
        {
            if (serverState != null && serverState.remaining_seconds > 0f)
                serverState.remaining_seconds = Mathf.Max(0f, serverState.remaining_seconds - Time.unscaledDeltaTime);
            return;
        }

        if (CurrentRecipe == null || IsBatchReady)
            return;

        elapsedSeconds = Mathf.Min(
            elapsedSeconds + Time.deltaTime * SpeedMultiplier,
            CurrentRecipe.DurationSeconds
        );
    }

    public bool TryUpgrade()
    {
        if (!CanUpgrade)
            return false;

        if (apiClient != null)
        {
            requestPending = true;
            apiClient.RequestProductionUpgrade(buildingKey, FinishRequest, FailRequest);
            return true;
        }

        GardenProductionConfig.UpgradeLevel upgrade = LocalUpgrade;
        upgradeInProgress = true;

        try
        {
            if (!coinsManager.TrySpendCoins(upgrade.CoinCost))
                return false;

            currentLevel++;
            SpeedMultiplier = upgrade.SpeedMultiplier;
            RefreshAvailableRecipes();
            recipeIndex = availableRecipes.IndexOf(CurrentRecipe);
            return true;
        }
        finally
        {
            upgradeInProgress = false;
        }
    }

    public bool TryCollect()
    {
        if (!CanCollect)
            return false;

        if (apiClient != null)
        {
            requestPending = true;
            apiClient.RequestProductionCollect(buildingKey, FinishRequest, FailRequest);
            return true;
        }

        PlayerIngredientInventory inventory = PlayerIngredientInventory.Instance;

        if (inventory == null ||
            !inventory.TryAddIngredient(CurrentRecipe.Ingredient, CurrentRecipe.YieldAmount))
        {
            return false;
        }

        int nextRecipeIndex = (recipeIndex + 1) % availableRecipes.Count;
        StartRecipe(nextRecipeIndex);
        return true;
    }

    public void LoadFromServer(ProductionData state)
    {
        if (!isActiveAndEnabled || state.current_level < 1 || state.duration_seconds <= 0f ||
            state.remaining_seconds < 0f || state.speed_multiplier < 1f)
            return;

        serverState = state;
        if (currentLevel != state.current_level)
        {
            currentLevel = state.current_level;
            RefreshAvailableRecipes();
        }
        SpeedMultiplier = state.speed_multiplier;
        CurrentRecipe = availableRecipes.Find(recipe => (int)recipe.Ingredient == state.ingredient_type);
    }

    private void FinishRequest() => requestPending = false;

    private void FailRequest(string error)
    {
        FinishRequest();
        Debug.LogWarning($"[{buildingKey}] {error}", this);
    }

    private void RefreshAvailableRecipes()
    {
        availableRecipes.Clear();

        foreach (GardenProductionConfig.Recipe recipe in configuration.Recipes)
        {
            if (recipe.RequiredBuildingLevel <= currentLevel)
                availableRecipes.Add(recipe);
        }
    }

    private void StartRecipe(int index)
    {
        recipeIndex = index;
        CurrentRecipe = availableRecipes[index];
        elapsedSeconds = 0f;
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class GardenProduction : MonoBehaviour
{
    [SerializeField] private GardenProductionConfig configuration;

    [Header("Runtime State")]
    [SerializeField] private int currentLevel = 1;

    [Tooltip("Completed production work measured in seconds at base speed.")]
    [SerializeField] private float elapsedSeconds;

    private readonly List<GardenProductionConfig.Recipe> availableRecipes = new();
    private PlayerCoinsManager coinsManager;
    private int recipeIndex;
    private bool upgradeInProgress;

    public int CurrentLevel => currentLevel;
    public float SpeedMultiplier { get; private set; } = 1f;

    public GardenProductionConfig.Recipe CurrentRecipe { get; private set; }
    public IReadOnlyList<GardenProductionConfig.Recipe> AvailableRecipes => availableRecipes;

    public GardenProductionConfig.UpgradeLevel NextUpgrade =>
        configuration != null && currentLevel <= configuration.UpgradeLevels.Count
            ? configuration.UpgradeLevels[currentLevel - 1]
            : null;

    public bool CanUpgrade
    {
        get
        {
            GardenProductionConfig.UpgradeLevel upgrade = NextUpgrade;
            return isActiveAndEnabled && !upgradeInProgress &&
                coinsManager != null && upgrade != null &&
                coinsManager.HasEnoughCoins(upgrade.CoinCost);
        }
    }

    public float Progress => CurrentRecipe == null
        ? 0f
        : Mathf.Clamp01(elapsedSeconds / CurrentRecipe.DurationSeconds);

    public float RemainingSeconds => CurrentRecipe == null
        ? 0f
        : Mathf.Max(0f, CurrentRecipe.DurationSeconds - elapsedSeconds) / SpeedMultiplier;

    public bool IsBatchReady => CurrentRecipe != null &&
        elapsedSeconds >= CurrentRecipe.DurationSeconds;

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
        StartRecipe(0);
    }

    private void Update()
    {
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

        GardenProductionConfig.UpgradeLevel upgrade = NextUpgrade;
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
        if (!isActiveAndEnabled || !IsBatchReady)
            return false;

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

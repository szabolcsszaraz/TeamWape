using System;
using UnityEngine;

[DisallowMultipleComponent]
public class GardenProduction : MonoBehaviour
{
    [SerializeField] private GardenProductionConfig configuration;

    [Header("Runtime State")]
    [SerializeField] private float elapsedSeconds;

    private int recipeIndex;

    public GardenProductionConfig.Recipe CurrentRecipe { get; private set; }

    public float Progress => CurrentRecipe == null
        ? 0f
        : Mathf.Clamp01(elapsedSeconds / CurrentRecipe.DurationSeconds);

    public bool IsBatchReady => CurrentRecipe != null &&
        elapsedSeconds >= CurrentRecipe.DurationSeconds;

    private void Awake()
    {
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

        StartRecipe(0);
    }

    private void Update()
    {
        if (CurrentRecipe == null || IsBatchReady)
            return;

        elapsedSeconds = Mathf.Min(
            elapsedSeconds + Time.deltaTime,
            CurrentRecipe.DurationSeconds
        );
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

        int nextRecipeIndex = (recipeIndex + 1) % configuration.Recipes.Count;
        StartRecipe(nextRecipeIndex);
        return true;
    }

    private void StartRecipe(int index)
    {
        recipeIndex = index;
        CurrentRecipe = configuration.Recipes[index];
        elapsedSeconds = 0f;
    }
}
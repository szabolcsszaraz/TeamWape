using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class NewDayReadiness : MonoBehaviour
{
    [Serializable]
    private class ResourceRecommendation
    {
        [SerializeField] private IngredientType ingredient;
        [SerializeField, Min(0)] private int recommendedAmount;

        public IngredientType Ingredient => ingredient;
        public int RecommendedAmount => recommendedAmount;

        public ResourceRecommendation(
            IngredientType ingredient,
            int recommendedAmount
        )
        {
            this.ingredient = ingredient;
            this.recommendedAmount = recommendedAmount;
        }
    }

    [SerializeField] private List<ResourceRecommendation> recommendedResources = new()
    {
        new(IngredientType.Fruit, 3),
        new(IngredientType.Vegetable, 2),
        new(IngredientType.Meat, 2)
    };

    public (
        IReadOnlyList<(string BuildingName, IngredientType Ingredient, float RemainingSeconds)>
            ActiveProduction,
        IReadOnlyList<(IngredientType Ingredient, int Current, int Recommended, int Missing)>
            ResourceShortages
    ) Evaluate()
    {
        var activeProduction =
            new List<(string BuildingName, IngredientType Ingredient, float RemainingSeconds)>();

        foreach (GardenProduction building in
                 FindObjectsByType<GardenProduction>(FindObjectsSortMode.None))
        {
            var recipe = building.CurrentRecipe;

            if (!building.isActiveAndEnabled || recipe == null || building.IsBatchReady)
                continue;

            activeProduction.Add((
                building.gameObject.name,
                recipe.Ingredient,
                building.RemainingSeconds
            ));
        }

        var targets = new Dictionary<IngredientType, int>();

        foreach (ResourceRecommendation recommendation in recommendedResources)
        {
            if (recommendation == null || recommendation.RecommendedAmount <= 0)
                continue;

            targets.TryGetValue(recommendation.Ingredient, out int previousAmount);
            targets[recommendation.Ingredient] =
                Mathf.Max(previousAmount, recommendation.RecommendedAmount);
        }

        var shortages =
            new List<(IngredientType Ingredient, int Current, int Recommended, int Missing)>();
        PlayerIngredientInventory inventory = PlayerIngredientInventory.Instance;

        foreach (var target in targets)
        {
            int current = inventory != null ? inventory.GetAmount(target.Key) : 0;
            int missing = target.Value - current;

            if (missing > 0)
                shortages.Add((target.Key, current, target.Value, missing));
        }

        return (activeProduction, shortages);
    }
}

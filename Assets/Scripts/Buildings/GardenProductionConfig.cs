using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "GardenProductionConfig",
    menuName = "TeamWape/Production/Garden Configuration"
)]
public class GardenProductionConfig : ScriptableObject
{
    [Serializable]
    public class Recipe
    {
        [SerializeField] private IngredientType ingredient;
        [SerializeField, Min(0.1f)] private float durationSeconds = 10f;
        [SerializeField, Min(1)] private int yieldAmount = 1;
        [SerializeField, Min(1)] private int requiredBuildingLevel = 1;

        public IngredientType Ingredient => ingredient;
        public float DurationSeconds => durationSeconds;
        public int YieldAmount => yieldAmount;
        public int RequiredBuildingLevel => Mathf.Max(1, requiredBuildingLevel);
    }

    [Serializable]
    public class UpgradeLevel
    {
        [SerializeField, Min(0)] private int coinCost;

        [Tooltip("Production speed relative to the building's base speed.")]
        [SerializeField, Min(1f)] private float speedMultiplier = 1f;

        public int CoinCost => coinCost;
        public float SpeedMultiplier => speedMultiplier;
    }

    [SerializeField] private List<Recipe> recipes = new();

    [Tooltip("The first entry unlocks level 2, the second unlocks level 3.")]
    [SerializeField] private List<UpgradeLevel> upgradeLevels = new();

    public IReadOnlyList<Recipe> Recipes => recipes;
    public IReadOnlyList<UpgradeLevel> UpgradeLevels => upgradeLevels;
}

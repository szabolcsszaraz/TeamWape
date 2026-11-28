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

        public IngredientType Ingredient => ingredient;
        public float DurationSeconds => durationSeconds;
        public int YieldAmount => yieldAmount;
    }

    [SerializeField] private List<Recipe> recipes = new();

    public IReadOnlyList<Recipe> Recipes => recipes;
}
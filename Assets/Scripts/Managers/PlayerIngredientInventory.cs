using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerIngredientInventory : MonoBehaviour
{
    public static PlayerIngredientInventory Instance { get; private set; }

    [Serializable]
    private class IngredientStack
    {
        public IngredientType ingredient;
        public int amount;
    }

    [Header("Runtime Inventory")]
    [SerializeField] private List<IngredientStack> ingredients = new();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ingredients.Clear();
    }

    public int GetAmount(IngredientType ingredient)
    {
        IngredientStack stack = ingredients.Find(
            item => item.ingredient == ingredient
        );

        return stack != null ? stack.amount : 0;
    }

    public bool TryAddIngredient(IngredientType ingredient, int amount)
    {
        if (amount <= 0 || !Enum.IsDefined(typeof(IngredientType), ingredient))
            return false;

        IngredientStack stack = ingredients.Find(
            item => item.ingredient == ingredient
        );

        if (stack == null)
        {
            ingredients.Add(new IngredientStack
            {
                ingredient = ingredient,
                amount = amount
            });

            return true;
        }

        if (stack.amount > int.MaxValue - amount)
            return false;

        stack.amount += amount;
        return true;
    }

    public bool TryRemoveIngredient(IngredientType ingredient, int amount)
    {
        if (amount <= 0)
            return false;

        IngredientStack stack = ingredients.Find(
            item => item.ingredient == ingredient
        );

        if (stack == null || stack.amount < amount)
            return false;

        stack.amount -= amount;

        if (stack.amount == 0)
            ingredients.Remove(stack);

        return true;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}

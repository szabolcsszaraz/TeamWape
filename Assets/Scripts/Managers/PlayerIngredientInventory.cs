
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

    public event Action OnInventoryChanged;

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

    // SCRUM-132: Load saved inventory from MariaDB.
    public void LoadFromServer(PlayerInventoryData[] serverInventory)
    {
        if (serverInventory == null)
        {
            Debug.LogError(
                "PlayerIngredientInventory: Server inventory is null."
            );
            return;
        }

        List<IngredientStack> loadedIngredients = new();

        foreach (PlayerInventoryData item in serverInventory)
        {
            if (item == null ||
                item.amount < 0 ||
                !Enum.IsDefined(
                    typeof(IngredientType),
                    item.ingredient_type
                ))
            {
                Debug.LogError(
                    "PlayerIngredientInventory: Invalid server inventory item."
                );
                return;
            }

            IngredientType ingredient = (IngredientType)item.ingredient_type;

            if (loadedIngredients.Exists(
                stack => stack.ingredient == ingredient
            ))
            {
                Debug.LogError(
                    "PlayerIngredientInventory: Duplicate ingredient type."
                );
                return;
            }

            if (item.amount == 0)
                continue;

            loadedIngredients.Add(new IngredientStack
            {
                ingredient = ingredient,
                amount = item.amount
            });
        }

        // Replace the previous inventory only after validation.
        ingredients.Clear();
        ingredients.AddRange(loadedIngredients);

        OnInventoryChanged?.Invoke();

        Debug.Log(
            $"PlayerIngredientInventory: Loaded {ingredients.Count} " +
            "ingredient types from server." +
            $"{ingredients.Count} types with positive amounts."
        );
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
        if (amount <= 0 ||
            !Enum.IsDefined(typeof(IngredientType), ingredient))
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

            OnInventoryChanged?.Invoke();
            return true;
        }

        if (stack.amount > int.MaxValue - amount)
            return false;

        stack.amount += amount;

        OnInventoryChanged?.Invoke();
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

        OnInventoryChanged?.Invoke();
        return true;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}

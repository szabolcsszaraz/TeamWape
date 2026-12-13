using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerResourcesManager : MonoBehaviour
{
    [Serializable]
    public class ConversionRate
    {
        [SerializeField] private IngredientType ingredient;
        [SerializeField, Min(1)] private int ingredientAmount;
        [SerializeField, Min(1)] private int resourceAmount;

        public IngredientType Ingredient => ingredient;
        public int IngredientAmount => ingredientAmount;
        public int ResourceAmount => resourceAmount;

        public ConversionRate(
            IngredientType ingredient,
            int ingredientAmount,
            int resourceAmount
        )
        {
            this.ingredient = ingredient;
            this.ingredientAmount = ingredientAmount;
            this.resourceAmount = resourceAmount;
        }
    }

    [SerializeField, Min(0)] private int startingResources = 150;

    [Header("Conversion Rates")]
    [SerializeField] private List<ConversionRate> conversionRates = new()
    {
        new(IngredientType.Fruit, 10, 5),
        new(IngredientType.Vegetable, 10, 11),
        new(IngredientType.Herbs, 10, 14),
        new(IngredientType.Meat, 10, 15),
        new(IngredientType.Eggs, 10, 18)
    };

    [Header("Runtime State")]
    [SerializeField] private int currentResources;
    private ApiClient apiClient;
    private bool conversionPending;

    public int CurrentResources => currentResources;
    public IReadOnlyList<ConversionRate> ConversionRates => conversionRates;

    public event Action<int> OnResourcesChanged;

    private void Awake()
    {
        currentResources = Mathf.Max(0, startingResources);
        apiClient = FindFirstObjectByType<ApiClient>();
    }

    public bool CanConvert(IngredientType ingredient)
    {
        ConversionRate rate = FindRate(ingredient);
        return CanConvert(rate, PlayerIngredientInventory.Instance);
    }

    public bool TryConvert(IngredientType ingredient)
    {
        ConversionRate rate = FindRate(ingredient);
        PlayerIngredientInventory inventory = PlayerIngredientInventory.Instance;

        if (!CanConvert(rate, inventory))
            return false;

        if (apiClient != null)
        {
            conversionPending = true;
            apiClient.RequestIngredientConversion(ingredient,
                () => conversionPending = false,
                error =>
                {
                    conversionPending = false;
                    Debug.LogWarning("[Resources] " + error, this);
                });
            return true;
        }

        if (!inventory.TryRemoveIngredient(ingredient, rate.IngredientAmount))
            return false;

        currentResources += rate.ResourceAmount;
        OnResourcesChanged?.Invoke(currentResources);
        return true;
    }

    private ConversionRate FindRate(IngredientType ingredient)
    {
        return conversionRates.Find(
            rate => rate != null && rate.Ingredient == ingredient
        );
    }


    public void LoadConversionRates(ConversionRateData[] rates)
    {
        conversionRates.Clear();
        foreach (ConversionRateData rate in rates)
        {
            conversionRates.Add(new ConversionRate(
                (IngredientType)rate.ingredient_type, rate.ingredient_amount, rate.resource_amount));
        }
    }

    // SCRUM-132: Load Resources from the backend.
    public void LoadFromServer(int resources)
    {
        if (resources < 0)
        {
            Debug.LogError(
                "PlayerResourcesManager: Invalid server Resources value."
            );
            return;
        }

        currentResources = resources;

        OnResourcesChanged?.Invoke(currentResources);

        Debug.Log(
            $"PlayerResourcesManager: Loaded from server. Resources={currentResources}"
        );
    }


    private bool CanConvert(ConversionRate rate, PlayerIngredientInventory inventory)
    {
        return isActiveAndEnabled &&
            !conversionPending &&
            (apiClient == null || apiClient.CanSendProductionAction) &&
            rate != null &&
            inventory != null &&
            rate.IngredientAmount > 0 &&
            rate.ResourceAmount > 0 &&
            currentResources <= int.MaxValue - rate.ResourceAmount &&
            inventory.GetAmount(rate.Ingredient) >= rate.IngredientAmount;
    }
}

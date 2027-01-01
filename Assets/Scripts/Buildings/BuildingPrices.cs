using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class BuildingPrices : MonoBehaviour
{
    [Serializable]
    public sealed class RepairPrice
    {
        public string building_key;
        public int coins;
        public int resources;
        public int duration_seconds;
        public int required_completed_waves;
    }

    [Serializable]
    public sealed class UpgradePrice
    {
        public string building_key;
        public int target_level;
        public int coins;
        public int resources;
        public int duration_seconds;
        public int required_resort_level;
    }

    [Serializable]
    public sealed class PriceList
    {
        public int rules_version;
        public RepairPrice[] repairs = Array.Empty<RepairPrice>();
        public UpgradePrice[] upgrades = Array.Empty<UpgradePrice>();
    }

    [SerializeField] private PriceList prices = new PriceList();

    public PriceList Prices => prices;

    public bool HasPrices =>
        prices != null &&
        (prices.repairs.Length > 0 || prices.upgrades.Length > 0);

    public void SetPrices(PriceList newPrices)
    {
        prices = newPrices;
    }

    public int GetRepairResourceCost(string buildingKey)
    {
        if (prices?.repairs == null)
        {
            return 0;
        }

        foreach (RepairPrice price in prices.repairs)
        {
            if (price != null && price.building_key == buildingKey)
            {
                return Mathf.Max(0, price.resources);
            }
        }

        return 0;
    }

    public int GetUpgradeResourceCost(string buildingKey, int targetLevel)
    {
        if (prices?.upgrades == null)
        {
            return 0;
        }

        foreach (UpgradePrice price in prices.upgrades)
        {
            if (price != null &&
                price.building_key == buildingKey &&
                price.target_level == targetLevel)
            {
                return Mathf.Max(0, price.resources);
            }
        }

        return 0;
    }

    public static bool HasEnoughResources(PlayerResourcesManager wallet, int cost)
    {
        return cost == 0 || (wallet != null && wallet.CurrentResources >= cost);
    }

    public static string FormatCost(int coins, int resources)
    {
        if (coins == 0)
        {
            return resources == 0 ? "Free" : $"{resources} Resources";
        }

        return resources == 0
            ? $"{coins} Coins"
            : $"{coins} Coins + {resources} Resources";
    }

    public static string FormatMissingCost(int missingCoins, int missingResources)
    {
        if (missingCoins <= 0 && missingResources <= 0)
        {
            return string.Empty;
        }

        return $"\n<color=#E85A54>Need {FormatCost(missingCoins, missingResources)} more</color>";
    }
}
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WorkerPerformanceUI : MonoBehaviour
{
    [Serializable]
    private struct UpgradePrice
    {
        public int coins;
        public int resources;

        public UpgradePrice(int coins, int resources)
        {
            this.coins = coins;
            this.resources = resources;
        }
    }

    [Header("Worker")]
    [SerializeField] private WorkerData worker;

    [Header("Upgrade Cost")]
    [SerializeField] private PlayerCoinsManager coinsManager;
    [SerializeField] private UpgradePrice[] upgradePrices =
    {
        new UpgradePrice(100, 0),
        new UpgradePrice(100, 0),
        new UpgradePrice(100, 0),
        new UpgradePrice(100, 0)
    };

    [Header("UI References")]
    [SerializeField] private TMP_Text workerNameText;
    [SerializeField] private TMP_Text performanceLevelText;
    [SerializeField] private TMP_Text performanceMultiplierText;
    [SerializeField] private Button upgradeButton;
    [SerializeField] private TMP_Text upgradeButtonText;

    private PlayerResourcesManager resourcesManager;
    private ApiClient apiClient;

    public void GetUpgradePrice(int targetLevel, out int coins, out int resources)
    {
        int index = targetLevel - WorkerData.MinPerformanceLevel - 1;
        UpgradePrice price = upgradePrices != null && index >= 0 && index < upgradePrices.Length
            ? upgradePrices[index]
            : new UpgradePrice(100, 0);

        coins = Mathf.Max(0, price.coins);
        resources = Mathf.Max(0, price.resources);
    }

    private bool CanAffordUpgrade(int coinCost, int resourceCost)
    {
        return coinsManager != null &&
            coinsManager.HasEnoughCoins(coinCost) &&
            (resourceCost == 0 ||
                (apiClient != null &&
                 resourcesManager != null &&
                 resourcesManager.CurrentResources >= resourceCost));
    }

    private void OnEnable()
    {
        resourcesManager = FindFirstObjectByType<PlayerResourcesManager>();
        apiClient = FindFirstObjectByType<ApiClient>();

        if (coinsManager != null)
        {
            coinsManager.OnCoinsChanged += HandleBalanceChanged;
        }

        if (resourcesManager != null)
        {
            resourcesManager.OnResourcesChanged += HandleBalanceChanged;
        }

        if (worker != null)
        {
            worker.OnPerformanceLevelChanged += HandleLevelChanged;
        }

        if (upgradeButton != null)
        {
            upgradeButton.onClick.AddListener(UpgradeWorker);
        }

        RefreshUI();
    }

    private void OnDisable()
    {
        if (coinsManager != null)
        {
            coinsManager.OnCoinsChanged -= HandleBalanceChanged;
        }

        if (resourcesManager != null)
        {
            resourcesManager.OnResourcesChanged -= HandleBalanceChanged;
        }

        if (worker != null)
        {
            worker.OnPerformanceLevelChanged -= HandleLevelChanged;
        }

        if (upgradeButton != null)
        {
            upgradeButton.onClick.RemoveListener(UpgradeWorker);
        }
    }

    private void HandleLevelChanged(WorkerData changedWorker, int newLevel)
    {
        if (changedWorker == worker)
        {
            RefreshUI();
        }
    }

    public void SetWorker(WorkerData newWorker)
    {
        if (worker != null && isActiveAndEnabled)
        {
            worker.OnPerformanceLevelChanged -= HandleLevelChanged;
        }

        worker = newWorker;

        if (worker != null && isActiveAndEnabled)
        {
            worker.OnPerformanceLevelChanged += HandleLevelChanged;
        }

        RefreshUI();
    }

    public void UpgradeWorker()
    {
        WorkerData workerToUpgrade = worker;
        if (workerToUpgrade == null || !workerToUpgrade.CanUpgrade())
        {
            return;
        }

        GetUpgradePrice(workerToUpgrade.PerformanceLevel + 1, out int coinCost, out int resourceCost);
        if (!CanAffordUpgrade(coinCost, resourceCost))
        {
            return;
        }

        if (apiClient != null)
        {
            if (apiClient.CanSendPlayerAction)
            {
                apiClient.UpgradeWorker(workerToUpgrade.WorkerKey);
            }

            return;
        }

        PlayerCoinsManager wallet = coinsManager;
        if (!wallet.TrySpendCoins(coinCost))
        {
            RefreshUpgradeButton();
            return;
        }

        if (workerToUpgrade == null || !workerToUpgrade.UpgradePerformance())
        {
            wallet.AddCoins(coinCost);
        }
    }

    private void HandleBalanceChanged(int currentBalance)
    {
        RefreshUpgradeButton();
    }

    private void RefreshUI()
    {
        if (worker == null)
        {
            if (workerNameText != null)
                workerNameText.text = "No Worker Selected";

            if (performanceLevelText != null)
                performanceLevelText.text = "Level -";

            if (performanceMultiplierText != null)
                performanceMultiplierText.text = "Performance: -";

            RefreshUpgradeButton();
            return;
        }

        if (workerNameText != null)
        {
            workerNameText.text = worker.WorkerName;
        }

        if (performanceLevelText != null)
        {
            performanceLevelText.text =
                $"Level {worker.PerformanceLevel} / {WorkerData.MaxPerformanceLevel}";
        }

        if (performanceMultiplierText != null)
        {
            performanceMultiplierText.text =
                $"Performance: {worker.PerformanceMultiplier * 100f:0}%";
        }

        RefreshUpgradeButton();
    }

    private void RefreshUpgradeButton()
    {
        bool canUpgrade = worker != null && worker.CanUpgrade();
        int coinCost = 0;
        int resourceCost = 0;

        if (canUpgrade)
        {
            GetUpgradePrice(worker.PerformanceLevel + 1, out coinCost, out resourceCost);
        }

        if (upgradeButton != null)
        {
            upgradeButton.interactable = canUpgrade && CanAffordUpgrade(coinCost, resourceCost);
        }

        if (upgradeButtonText != null)
        {
            upgradeButtonText.text = worker == null
                ? "Upgrade"
                : canUpgrade
                    ? $"Upgrade ({FormatPrice(coinCost, resourceCost)})"
                    : "Max Level";
        }
    }

    private static string FormatPrice(int coins, int resources)
    {
        if (coins == 0)
        {
            return resources == 0 ? "Free" : $"{resources} Resources";
        }

        return resources == 0
            ? $"{coins} Coins"
            : $"{coins} Coins + {resources} Resources";
    }
}
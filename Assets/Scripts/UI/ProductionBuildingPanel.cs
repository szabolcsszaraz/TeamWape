using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(BuildingWorkersUI))]
public class ProductionBuildingPanel : MonoBehaviour
{
    [SerializeField] private TMP_Text buildingNameText;
    [SerializeField] private TMP_Text workerCountText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text speedText;
    [SerializeField] private TMP_Text qualityText;
    [SerializeField] private GameObject actionSection;
    [SerializeField] private Button actionButton;
    [SerializeField] private TMP_Text actionButtonText;

    private BuildingWorkersUI workersUI;
    private BuildingPrices buildingPrices;
    private PlayerCoinsManager coinsManager;
    private PlayerResourcesManager resourcesManager;
    private ApiClient apiClient;
    private GardenProduction selectedProduction;
    private BuildingUpgrade selectedUpgrade;

    private bool showingProduction;
    private bool workersUiWasEnabled;
    private string displayedStatus;
    private string displayedAction;
    private int displayedLevel = -1;
    private float displayedSpeed;

    private void Awake()
    {
        workersUI = GetComponent<BuildingWorkersUI>();
    }

    private void OnEnable()
    {
        buildingPrices = FindFirstObjectByType<BuildingPrices>();
        coinsManager = FindFirstObjectByType<PlayerCoinsManager>();
        resourcesManager = FindFirstObjectByType<PlayerResourcesManager>();
        apiClient = FindFirstObjectByType<ApiClient>();

        if (actionButton != null)
            actionButton.onClick.AddListener(HandleUpgrade);
    }

    private void OnDisable()
    {
        if (actionButton != null)
            actionButton.onClick.RemoveListener(HandleUpgrade);

        Clear();
    }

    private void LateUpdate()
    {
        if (!showingProduction)
            return;

        if (selectedProduction == null)
        {
            gameObject.SetActive(false);
            return;
        }

        RefreshDisplay();
    }

    public void Show(GardenProduction production)
    {
        if (production == null || actionButton == null || actionSection == null)
            return;

        if (!showingProduction)
        {
            workersUiWasEnabled = workersUI.enabled;
            workersUI.SetBuilding(null);
            workersUI.enabled = false;
            showingProduction = true;
        }

        selectedProduction = production;
        selectedUpgrade = production.GetComponent<BuildingUpgrade>();
        displayedLevel = -1;
        displayedStatus = null;
        displayedAction = null;

        if (buildingNameText != null)
            buildingNameText.text = production.gameObject.name;

        if (workerCountText != null)
            workerCountText.text = string.Empty;

        if (qualityText != null)
            qualityText.text = string.Empty;

        if (statusText != null)
            statusText.color = Color.white;

        actionSection.SetActive(true);
        actionButton.gameObject.SetActive(true);
        RefreshDisplay();
    }

    public void Clear()
    {
        if (!showingProduction)
            return;

        showingProduction = false;
        selectedProduction = null;
        selectedUpgrade = null;
        workersUI.enabled = workersUiWasEnabled;
    }

    private int GetUpgradeResourceCost()
    {
        return buildingPrices != null
            ? buildingPrices.GetUpgradeResourceCost(
                selectedProduction.BuildingKey,
                selectedProduction.CurrentLevel + 1
            )
            : 0;
    }

    private bool CanStartUpgrade(int resourceCost)
    {
        if (apiClient != null &&
            (selectedUpgrade == null ||
             selectedUpgrade.IsUpgrading ||
             !selectedUpgrade.MeetsResortLevelRequirement))
        {
            return false;
        }

        return selectedProduction.CanUpgrade &&
            (resourceCost == 0 ||
                (apiClient != null && BuildingPrices.HasEnoughResources(resourcesManager, resourceCost)));
    }

    private void HandleUpgrade()
    {
        if (selectedProduction == null)
            return;

        if (CanStartUpgrade(GetUpgradeResourceCost()))
        {
            selectedProduction.TryUpgrade();
        }

        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        int level = selectedProduction.CurrentLevel;
        float speed = selectedProduction.SpeedMultiplier;
        int? upgradeCost = selectedProduction.NextUpgradeCost;
        int resourceCost = upgradeCost.HasValue ? GetUpgradeResourceCost() : 0;
        bool upgrading = selectedUpgrade != null && selectedUpgrade.IsUpgrading;

        string status = upgrading
            ? "Status: Upgrading"
            : selectedProduction.IsBatchReady ? "Status: Ready" : "Status: Producing";
        string action = BuildActionLabel(level, upgradeCost, resourceCost, upgrading);

        actionButton.interactable = CanStartUpgrade(resourceCost);

        if (displayedStatus != status && statusText != null)
            statusText.text = status;

        if (displayedLevel != level && levelText != null)
            levelText.text = $"Level: {level}";

        if ((displayedLevel != level || displayedSpeed != speed) && speedText != null)
            speedText.text = $"Speed: {speed:0.##}x";

        if (displayedAction != action && actionButtonText != null)
            actionButtonText.text = action;

        displayedStatus = status;
        displayedLevel = level;
        displayedSpeed = speed;
        displayedAction = action;
    }

    private string BuildActionLabel(int level, int? coinCost, int resourceCost, bool upgrading)
    {
        if (upgrading)
        {
            int remaining = Mathf.CeilToInt(selectedUpgrade.UpgradeRemainingTime);
            return $"Upgrading to Lv. {selectedUpgrade.UpgradingToLevel}\n" +
                $"Remaining {remaining / 60:00}:{remaining % 60:00}";
        }

        if (!coinCost.HasValue)
        {
            return "Max level";
        }

        string label = $"Upgrade Lv. {level + 1}\n{BuildingPrices.FormatCost(coinCost.Value, resourceCost)}";

        if (apiClient != null && selectedUpgrade == null)
        {
            return $"{label}\nUpgrade unavailable";
        }

        if (selectedUpgrade != null && !selectedUpgrade.MeetsResortLevelRequirement)
        {
            return $"{label}\nRequires Resort Level {selectedUpgrade.MinimumRequiredResortLevel}";
        }

        int missingCoins = coinsManager != null ? coinsManager.GetMissingCoins(coinCost.Value) : 0;
        int resourceBalance = resourcesManager != null ? resourcesManager.CurrentResources : 0;
        int missingResources = Mathf.Max(0, resourceCost - resourceBalance);

        return label + BuildingPrices.FormatMissingCost(missingCoins, missingResources);
    }
}
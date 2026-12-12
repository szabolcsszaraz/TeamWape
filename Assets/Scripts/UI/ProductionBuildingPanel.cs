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
    private GardenProduction selectedProduction;
    private bool showingProduction;
    private bool workersUiWasEnabled;
    private int displayedLevel = -1;
    private bool displayedReady;
    private int? displayedUpgradeCost;

    private void Awake()
    {
        workersUI = GetComponent<BuildingWorkersUI>();
    }

    private void OnEnable()
    {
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
        displayedLevel = -1;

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
        workersUI.enabled = workersUiWasEnabled;
    }

    private void HandleUpgrade()
    {
        if (selectedProduction == null)
            return;

        selectedProduction.TryUpgrade();
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        actionButton.interactable = selectedProduction.CanUpgrade;

        int level = selectedProduction.CurrentLevel;
        bool ready = selectedProduction.IsBatchReady;
        int? upgradeCost = selectedProduction.NextUpgradeCost;

        if (level == displayedLevel && ready == displayedReady && upgradeCost == displayedUpgradeCost)
            return;

        displayedLevel = level;
        displayedReady = ready;
        displayedUpgradeCost = upgradeCost;

        if (statusText != null)
            statusText.text = ready ? "Status: Ready" : "Status: Producing";

        if (levelText != null)
            levelText.text = $"Level: {level}";

        if (speedText != null)
            speedText.text = $"Speed: {selectedProduction.SpeedMultiplier:0.##}x";

        if (actionButtonText != null)
        {
            actionButtonText.text = !upgradeCost.HasValue
                ? "Max level"
                : $"Upgrade Lv. {level + 1}\n{upgradeCost.Value} Coins";
        }
    }
}

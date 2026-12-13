using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(GardenProduction))]
public class GardenProductionUI : MonoBehaviour
{
    [SerializeField] private Canvas productionCanvas;
    [SerializeField] private TMP_Text ingredientText;
    [SerializeField] private Slider progressSlider;
    [SerializeField] private Button collectButton;
    [SerializeField] private string productionVerb = "Growing";
    [SerializeField] private TMP_Text availableIngredientsText;

    private GardenProduction production;
    private Camera gameplayCamera;
    private GardenProductionConfig.Recipe displayedRecipe;
    private bool displayedReady;
    private int displayedLevel = -1;

    private void Awake()
    {
        production = GetComponent<GardenProduction>();

        if (productionCanvas == null || ingredientText == null ||
            progressSlider == null || collectButton == null)
        {
            Debug.LogError(
                "GardenProductionUI: Assign the canvas, label, progress slider, and collect button.",
                this
            );
            enabled = false;
            return;
        }

        collectButton.interactable = false;
    }

    private void OnEnable()
    {
        if (collectButton != null)
            collectButton.onClick.AddListener(HandleCollect);
    }

    private void OnDisable()
    {
        if (collectButton != null)
            collectButton.onClick.RemoveListener(HandleCollect);
    }

    private void Start()
    {
        gameplayCamera = Camera.main;

        if (gameplayCamera != null)
            productionCanvas.worldCamera = gameplayCamera;

        ingredientText.text = "Waiting for production";
        RefreshDisplay();
    }

    private void LateUpdate()
    {
        if (gameplayCamera != null)
        {
            productionCanvas.transform.rotation = gameplayCamera.transform.rotation;
        }

        RefreshDisplay();
    }

    private void HandleCollect()
    {
        production.TryCollect();
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        progressSlider.SetValueWithoutNotify(production.Progress);

        GardenProductionConfig.Recipe recipe = production.CurrentRecipe;
        bool isReady = production.IsBatchReady;
        collectButton.interactable = production.isActiveAndEnabled &&
            isReady && PlayerIngredientInventory.Instance != null;

        if (availableIngredientsText != null && displayedLevel != production.CurrentLevel)
        {
            displayedLevel = production.CurrentLevel;
            availableIngredientsText.text = string.Join(
                ", ",
                production.AvailableRecipes.Select(item => item.Ingredient)
            );
        }

        if (recipe == displayedRecipe && isReady == displayedReady)
            return;

        displayedRecipe = recipe;
        displayedReady = isReady;

        if (recipe == null)
        {
            ingredientText.text = "Waiting for production";
            return;
        }

        string verb = string.IsNullOrWhiteSpace(productionVerb)
            ? "Growing"
            : productionVerb;

        ingredientText.text = isReady
            ? $"{recipe.Ingredient} ready"
            : $"{verb} {recipe.Ingredient}";
    }

}

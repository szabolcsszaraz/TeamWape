using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class ResourceConversionUI : MonoBehaviour
{
    [Serializable]
    private class ConversionRow
    {
        [SerializeField] private IngredientType ingredient;
        [SerializeField] private TMP_Text detailsText;
        [SerializeField] private Button convertButton;

        public IngredientType Ingredient => ingredient;
        public TMP_Text DetailsText => detailsText;
        public Button ConvertButton => convertButton;
    }

    [SerializeField] private PlayerResourcesManager resourcesManager;
    [SerializeField] private MainGameplayHUD hud;
    [SerializeField] private GameObject conversionPanel;
    [SerializeField] private GameObject newDayWarningPanel;
    [SerializeField] private Button openButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private ConversionRow[] rows = Array.Empty<ConversionRow>();

    private const float RefreshInterval = 0.2f;

    private readonly List<(Button Button, UnityAction Callback)> rowListeners = new();
    private float nextRefreshTime;

    private bool CanOpenPanel =>
        resourcesManager != null &&
        resourcesManager.isActiveAndEnabled &&
        (newDayWarningPanel == null || !newDayWarningPanel.activeInHierarchy);

    private void Awake()
    {
        ClosePanel();
    }

    private void OnEnable()
    {
        if (openButton != null)
            openButton.onClick.AddListener(OpenPanel);

        if (closeButton != null)
            closeButton.onClick.AddListener(ClosePanel);

        if (resourcesManager != null)
        {
            resourcesManager.OnResourcesChanged += HandleResourcesChanged;
            HandleResourcesChanged(resourcesManager.CurrentResources);
        }

        foreach (ConversionRow row in rows)
        {
            if (row == null || row.ConvertButton == null)
                continue;

            IngredientType ingredient = row.Ingredient;
            UnityAction callback = () => ConvertIngredient(ingredient);
            row.ConvertButton.onClick.AddListener(callback);
            rowListeners.Add((row.ConvertButton, callback));
        }
    }

    private void Start()
    {
        if (resourcesManager != null)
            HandleResourcesChanged(resourcesManager.CurrentResources);
    }

    private void OnDisable()
    {
        if (openButton != null)
            openButton.onClick.RemoveListener(OpenPanel);

        if (closeButton != null)
            closeButton.onClick.RemoveListener(ClosePanel);

        if (resourcesManager != null)
            resourcesManager.OnResourcesChanged -= HandleResourcesChanged;

        foreach (var listener in rowListeners)
        {
            if (listener.Button != null)
                listener.Button.onClick.RemoveListener(listener.Callback);
        }

        rowListeners.Clear();
        ClosePanel();
    }

    private void LateUpdate()
    {
        bool canOpen = CanOpenPanel;

        if (openButton != null)
            openButton.interactable = canOpen;

        if (conversionPanel == null || !conversionPanel.activeSelf)
            return;

        if (!canOpen)
        {
            ClosePanel();
            return;
        }

        if (Time.unscaledTime >= nextRefreshTime)
            RefreshRows();
    }

    private void OpenPanel()
    {
        if (!CanOpenPanel || conversionPanel == null)
            return;

        RefreshRows();
        conversionPanel.transform.SetAsLastSibling();
        conversionPanel.SetActive(true);
    }

    private void ClosePanel()
    {
        if (conversionPanel != null)
            conversionPanel.SetActive(false);
    }

    private void ConvertIngredient(IngredientType ingredient)
    {
        if (!CanOpenPanel || conversionPanel == null || !conversionPanel.activeSelf)
            return;

        resourcesManager.TryConvert(ingredient);
        RefreshRows();
    }

    private void HandleResourcesChanged(int balance)
    {
        if (hud != null)
            hud.SetResources(balance);
    }

    private void RefreshRows()
    {
        PlayerIngredientInventory inventory = PlayerIngredientInventory.Instance;

        foreach (ConversionRow row in rows)
        {
            if (row == null || row.ConvertButton == null || row.DetailsText == null)
                continue;

            PlayerResourcesManager.ConversionRate rate = FindRate(row.Ingredient);
            row.ConvertButton.interactable =
                rate != null && resourcesManager.CanConvert(row.Ingredient);

            int stock = inventory != null ? inventory.GetAmount(row.Ingredient) : 0;
            string details = rate == null
                ? $"{row.Ingredient}: unavailable"
                : $"{row.Ingredient}: {stock} in stock\n" +
                  $"{rate.IngredientAmount} for {rate.ResourceAmount} Resources";

            if (row.DetailsText.text != details)
                row.DetailsText.text = details;
        }

        nextRefreshTime = Time.unscaledTime + RefreshInterval;
    }

    private PlayerResourcesManager.ConversionRate FindRate(IngredientType ingredient)
    {
        foreach (PlayerResourcesManager.ConversionRate rate in resourcesManager.ConversionRates)
        {
            if (rate != null && rate.Ingredient == ingredient)
                return rate;
        }

        return null;
    }
}

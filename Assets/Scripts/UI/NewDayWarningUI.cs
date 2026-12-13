using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class NewDayWarningUI : MonoBehaviour
{
    [SerializeField] private NewDayReadiness readiness;
    [SerializeField] private GameObject warningPanel;
    [SerializeField] private TMP_Text reportText;
    [SerializeField] private ScrollRect reportScroll;
    [SerializeField] private Button backButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private CanvasGroup[] panelsHiddenWhileOpen = Array.Empty<CanvasGroup>();

    private const float RefreshInterval = 0.25f;

    private readonly List<(CanvasGroup Group, float Alpha, bool Interactable, bool BlocksRaycasts)>
        hiddenPanelStates = new();

    private Action pendingContinuation;
    private float nextRefreshTime;

    private void Awake()
    {
        Close();
    }

    private void OnEnable()
    {
        if (backButton != null)
            backButton.onClick.AddListener(Close);

        if (continueButton != null)
            continueButton.onClick.AddListener(HandleContinue);
    }

    private void OnDisable()
    {
        if (backButton != null)
            backButton.onClick.RemoveListener(Close);

        if (continueButton != null)
            continueButton.onClick.RemoveListener(HandleContinue);

        Close();
    }

    private void Update()
    {
        if (pendingContinuation == null || Time.unscaledTime < nextRefreshTime)
            return;

        RefreshReport();
        nextRefreshTime = Time.unscaledTime + RefreshInterval;
    }

    public bool TryShow(Action onContinue)
    {
        if (pendingContinuation != null)
            return true;

        if (readiness == null || warningPanel == null || reportText == null ||
            backButton == null || continueButton == null || onContinue == null)
        {
            Debug.LogError(
                "NewDayWarningUI: Assign the readiness check, panel, report, and both buttons.",
                this
            );
            return false;
        }

        if (!RefreshReport())
            return false;

        pendingContinuation = onContinue;
        nextRefreshTime = Time.unscaledTime + RefreshInterval;
        HideOverlappingPanels();

        warningPanel.transform.SetAsLastSibling();
        warningPanel.SetActive(true);

        if (reportScroll != null)
        {
            Canvas.ForceUpdateCanvases();
            reportScroll.verticalNormalizedPosition = 1f;
        }

        return true;
    }

    public void Close()
    {
        pendingContinuation = null;

        if (warningPanel != null)
            warningPanel.SetActive(false);

        foreach (var state in hiddenPanelStates)
        {
            if (state.Group == null)
                continue;

            state.Group.alpha = state.Alpha;
            state.Group.interactable = state.Interactable;
            state.Group.blocksRaycasts = state.BlocksRaycasts;
        }

        hiddenPanelStates.Clear();
    }

    private void HideOverlappingPanels()
    {
        foreach (CanvasGroup panel in panelsHiddenWhileOpen)
        {
            if (panel == null || hiddenPanelStates.Exists(state => state.Group == panel))
                continue;

            hiddenPanelStates.Add((panel, panel.alpha, panel.interactable, panel.blocksRaycasts));
            panel.alpha = 0f;
            panel.interactable = false;
            panel.blocksRaycasts = false;
        }
    }

    private void HandleContinue()
    {
        Action continuation = pendingContinuation;
        Close();
        continuation?.Invoke();
    }

    private bool RefreshReport()
    {
        var report = readiness.Evaluate();
        var text = new StringBuilder();

        text.AppendLine("<b>Production in progress</b>");

        if (report.ActiveProduction.Count == 0)
        {
            text.AppendLine("No unfinished batches.");
        }
        else
        {
            foreach (var batch in report.ActiveProduction)
            {
                text.AppendLine(
                    $"{batch.BuildingName} - {batch.Ingredient}, " +
                    $"{Mathf.CeilToInt(batch.RemainingSeconds)}s left"
                );
            }
        }

        text.AppendLine();
        text.AppendLine("<b>Recommended stock for the next wave</b>");

        if (report.ResourceShortages.Count == 0)
        {
            text.Append("Stock meets recommendations.");
        }
        else
        {
            foreach (var shortage in report.ResourceShortages)
            {
                text.AppendLine(
                    $"{shortage.Ingredient}: {shortage.Current}/{shortage.Recommended} " +
                    $"({shortage.Missing} missing)"
                );
            }
        }

        string updatedReport = text.ToString().TrimEnd();

        if (reportText.text != updatedReport)
            reportText.text = updatedReport;

        return report.ActiveProduction.Count > 0 || report.ResourceShortages.Count > 0;
    }
}

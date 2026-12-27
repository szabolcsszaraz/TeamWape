
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DevGameControlsUI : MonoBehaviour
{
    [Header("Buttons")]
    [SerializeField] private Button startWaveButton;
    [SerializeField] private Button endDayButton;
    [SerializeField] private Button nextDayButton;

    [Header("Optional Status Text")]
    [SerializeField] private TMP_Text statusText;

    [Header("Next Day Warning")]
    [SerializeField] private NewDayWarningUI nextDayWarning;

    private DayStateManager dayManager;
    private WaveManager waveManager;
    private ApiClient apiClient;

    private void Start()
    {
        dayManager = DayStateManager.Instance;
        waveManager = WaveManager.Instance;
        apiClient = FindFirstObjectByType<ApiClient>();

        if (dayManager == null || waveManager == null)
        {
            Debug.LogError(
                "DevGameControlsUI: Missing manager!"
            );
            enabled = false;
            return;
        }

        if (startWaveButton != null)
            startWaveButton.onClick.AddListener(StartWave);

        if (endDayButton != null)
            endDayButton.onClick.AddListener(EndDay);

        if (nextDayButton != null)
            nextDayButton.onClick.AddListener(StartNextDay);

        dayManager.OnPhaseChanged += HandlePhaseChanged;
        dayManager.OnDayChanged += HandleDayChanged;

        waveManager.OnWaveStarted += HandleWaveStarted;
        if (apiClient != null)
            apiClient.OnProgressStatusChanged += UpdateUI;

        UpdateUI();
    }

    private void StartWave()
    {
        if (waveManager == null)
            return;

        waveManager.StartWave();
        UpdateUI();
    }

    private void EndDay()
    {
        if (dayManager == null)
            return;

        if (apiClient != null && !apiClient.IsPlayerLoaded)
        {
            apiClient.RefreshPlayer();
            return;
        }

        dayManager.StartPassivePhase();
        UpdateUI();
    }

    private void StartNextDay()
    {
        if (dayManager == null || !dayManager.IsPassivePhase)
            return;

        if (apiClient != null && apiClient.HasPendingWave)
        {
            apiClient.RetryWaveSave();
            return;
        }

        if (nextDayWarning != null && nextDayWarning.TryShow(AdvanceToNextDay))
            return;

        AdvanceToNextDay();
    }

    private void AdvanceToNextDay()
    {
        if (dayManager == null || !dayManager.IsPassivePhase)
            return;

        dayManager.StartNextDay();
        UpdateUI();
    }

    private void HandlePhaseChanged(DayPhase phase)
    {
        if (phase == DayPhase.Active && nextDayWarning != null)
            nextDayWarning.Close();

        UpdateUI();
    }

    private void HandleDayChanged(int day)
    {
        UpdateUI();
    }

    private void HandleWaveStarted(int wave)
    {
        UpdateUI();
    }

    private void UpdateUI()
    {
        if (dayManager == null || waveManager == null)
            return;

        bool isActive = dayManager.IsActivePhase;
        bool isPassive = dayManager.IsPassivePhase;

        bool canStartWave =
            isActive &&
            dayManager.CanPlay &&
            !waveManager.IsWaveActive;

        if (startWaveButton != null)
        {
            startWaveButton.interactable = canStartWave;
        }

        if (endDayButton != null)
        {
            endDayButton.interactable = isActive && (dayManager.CanPlay || (apiClient != null && !apiClient.IsPlayerLoaded));
        }

        if (nextDayButton != null)
        {
            nextDayButton.interactable = isPassive && (apiClient == null || !apiClient.IsWaveSaving);
        }

        if (statusText != null)
        {
            statusText.text =
                $"Day: {dayManager.CurrentDay}\n" +
                $"Phase: {dayManager.CurrentPhase}\n" +
                $"Wave: {waveManager.CurrentWave}";
            if (apiClient != null && !string.IsNullOrEmpty(apiClient.ProgressStatus))
                statusText.text += $"\n{apiClient.ProgressStatus}";
        }
    }

    private void OnDestroy()
    {
        if (apiClient != null)
            apiClient.OnProgressStatusChanged -= UpdateUI;

        if (startWaveButton != null)
            startWaveButton.onClick.RemoveListener(StartWave);

        if (endDayButton != null)
            endDayButton.onClick.RemoveListener(EndDay);

        if (nextDayButton != null)
            nextDayButton.onClick.RemoveListener(StartNextDay);

        if (dayManager != null)
        {
            dayManager.OnPhaseChanged -= HandlePhaseChanged;
            dayManager.OnDayChanged -= HandleDayChanged;
        }

        if (waveManager != null)
        {
            waveManager.OnWaveStarted -= HandleWaveStarted;
        }
    }
}

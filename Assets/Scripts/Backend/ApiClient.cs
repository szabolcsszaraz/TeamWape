using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class PlayerInventoryData
{
    public int ingredient_type;
    public int amount;
}

[Serializable]
public class ProductionData
{
    public string building_key;
    public int current_level;
    public int ingredient_type;
    public string production_status;
    public float remaining_seconds;
    public float duration_seconds;
    public float speed_multiplier;
    public bool can_upgrade;
    public int next_upgrade_cost;
}

[Serializable]
public class ConversionRateData
{
    public int ingredient_type;
    public int ingredient_amount;
    public int resource_amount;
}

[Serializable]
public class BuildingActionRules
{
    public int cost;
    public int duration_seconds;
    public int xp_reward;
    public int required_resort_level;
    public int required_completed_waves;
    public int seconds_per_gem;
}

[Serializable]
public class PlayerBuildingData
{
    public string building_key;
    public int current_level;
    public string repair_status;
    public string repair_ends_at;
    public string upgrade_ends_at;
    public int repair_remaining_seconds;
    public int upgrade_remaining_seconds;
    public bool is_repairing;
    public bool is_upgrading;
    public BuildingActionRules repair_rules;
    public BuildingActionRules next_upgrade_rules;
}

[Serializable]
public class OfflineSummary
{
    public int seconds;
    public int credited_seconds;
    public int coins;
    public bool limited;
    public int repairs;
    public int upgrades;
    public PlayerInventoryData[] ingredients;
}

[Serializable]
public class SavedWorker
{
    public string worker_key;
    public string building_key;
    public int performance_level;
}

[Serializable]
public class SavedServiceBoost
{
    public string building_key;
    public int used_day;
    public float remaining_seconds;
}

[Serializable]
public class PlayerData
{
    public string save_id;
    public SavedWorker[] workers;
    public string[] unlocked_areas;
    public SavedServiceBoost[] service_boosts;
    public OfflineSummary offline;
    public int id;
    public int coins;
    public int gems;
    public int resources;
    public int resort_level;
    public int current_xp;
    public int total_xp;
    public int current_day;
    public int last_completed_wave;
    public float resort_rating;
    public float guest_satisfaction;
    public PlayerInventoryData[] inventory;
    public PlayerBuildingData[] buildings;
    public ProductionData[] productions;
    public ConversionRateData[] conversion_rates;
}

[Serializable]
public class PlayerResponse
{
    public string status;
    public PlayerData player;
}

[Serializable]
public class BuildingUpgradeRequest
{
    public string building_key;
    public string request_id;
}

[Serializable]
public class IngredientConversionRequest
{
    public int ingredient_type;
    public string request_id;
}

[Serializable]
public class BuildingUpgradeResponse
{
    public string status;
    public string building_key;
    public int current_level;
    public int target_level;
    public int coins_remaining;
    public int duration_seconds;
}

[Serializable]
public class BuildingSkipResponse
{
    public string status;
    public string building_key;
    public int current_level;
    public int gems_spent;
    public int gems_remaining;
    public int xp_reward;
    public int resort_level;
    public int current_xp;
    public int total_xp;
}

[Serializable]
public class BuildingRepairStartResponse
{
    public string status;
    public string building_key;
    public int coins_remaining;
    public int duration_seconds;
}

[Serializable]
public class BuildingRepairSkipResponse
{
    public string status;
    public string building_key;
    public int gems_spent;
    public int gems_remaining;
    public int xp_reward;
    public int resort_level;
    public int current_xp;
    public int total_xp;
}

[Serializable]
public class ApiErrorResponse
{
    public string status;
    public string message;
}

[Serializable]
public class ApiActionStatus
{
    public string status;
    public string building_key;
}

[Serializable]
public class WaveCompletionRequest
{
    public int wave_number;
    public int day_number;
    public int total_requests;
    public int successful_requests;
    public float performance;
    public float guest_satisfaction;
}

[Serializable]
public class WaveCompletionResponse
{
    public string status;
    public int wave_number;
    public int coins_awarded;
    public int xp_awarded;
    public int coins;
    public int resort_level;
    public int current_xp;
    public int total_xp;
    public float resort_rating;
}

public class ApiClient : MonoBehaviour
{
    [Header("Backend Configuration")]
    [SerializeField] private string baseUrl = "http://localhost:8080";

    private AutosaveJournal journal;
    private int savedDay;
    private bool sessionRejected;
    private OfflineSummary pendingSummary;
    private bool resumePending = true;
    private bool away;
    private readonly ResortSimulationPause simulation = new();
    private int absenceVersion;
    private bool started;
    private bool paused;
    private bool unfocused;
    private float nextActivity;
    private string exitKey;

    private bool playerRequestInProgress;
    private bool actionRequestInProgress;
    private bool refreshRequested;
    private bool retryPlayerLoad;
    private float nextRecoveryTime;
    private ServicePerformanceTracker performanceTracker;
    private WaveCompletionRequest pendingWave;

    private const float RecoveryInterval = 5f;
    private const int FastRetryAttempts = 3;

    public bool IsPlayerLoaded { get; private set; }
    public bool IsWaveSaving { get; private set; }
    public bool HasPendingWave => pendingWave != null;
    public bool CanSimulate => IsPlayerLoaded && !simulation.Held;
    public bool CanSendPlayerAction => CanSimulate && !away && !sessionRejected && !retryPlayerLoad &&
        !HasPendingWave && !playerRequestInProgress && !actionRequestInProgress;
    public int LastCompletedWave { get; private set; }
    public string ProgressStatus { get; private set; }
    public event Action OnProgressStatusChanged;
    public event Action<WaveCompletionResponse> OnWaveSaved;

    private void Start()
    {
        simulation.Hold();
        started = true;
        performanceTracker = FindFirstObjectByType<ServicePerformanceTracker>();
        if (performanceTracker != null)
            performanceTracker.OnWaveResultStored += QueueWave;

        RefreshPlayer();
    }

    public void RefreshPlayer()
    {
        if (away || playerRequestInProgress || actionRequestInProgress || HasPendingWave)
        {
            refreshRequested = true;
            return;
        }
        refreshRequested = false;
        StartCoroutine(GetPlayer());
    }

    private void Update()
    {
        if (away) return;
        if (simulation.TryResume(away, resumePending || !IsPlayerLoaded, OfflineSummaryUI.IsVisible))
            OnProgressStatusChanged?.Invoke();
        if (IsPlayerLoaded && !resumePending && Time.unscaledTime >= nextActivity)
        {
            nextActivity = Time.unscaledTime + 30f;
            StartCoroutine(RecordActivity());
        }
        if (Time.unscaledTime < nextRecoveryTime || playerRequestInProgress || actionRequestInProgress)
            return;

        if (retryPlayerLoad && !HasPendingWave)
            RefreshPlayer();
    }

    private IEnumerator RecordActivity()
    {
        using var request = UnityWebRequest.Post(baseUrl.TrimEnd('/') + "/api/player/activity", "{}", "application/json");
        request.timeout = 5;
        if (SetAuthorization(request, out _))
            yield return request.SendWebRequest();
    }

    private void SaveExit()
    {
        GuestSatisfactionManager.Instance?.SaveInterruptedScore();
        // Requests are already journaled. Never depend on an HTTP round trip during quit.
        if (IsPlayerLoaded && !away && !resumePending)
            PlayerPrefs.SetString(exitKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
        PlayerPrefs.Save();
    }

    private void OnApplicationQuit() => SaveExit();

    private void OnApplicationPause(bool value)
    {
        paused = value;
        UpdatePresence();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        unfocused = !hasFocus;
        UpdatePresence();
    }

    private void UpdatePresence()
    {
        bool leaving = paused || unfocused;
        if (leaving == away) return;
        if (leaving)
        {
            SaveExit();
            // Guest tickets use Time.time. Offline production uses server deadlines.
            absenceVersion++;
            simulation.Hold();
            away = true;
            return;
        }
        away = false;
        resumePending = true;
        if (!started) return;
        RefreshPlayer();
    }

    private UnityWebRequest PlayerRequest(bool resuming)
    {
        string url = baseUrl.TrimEnd('/') + "/api/player";
        if (!resuming || !LoadSession()) return UnityWebRequest.Get(url);

        // A missing exit timestamp (e.g. crash) falls back to the server heartbeat.
        long seconds = int.MaxValue;
        if (long.TryParse(PlayerPrefs.GetString(exitKey), out long exit))
            seconds = Math.Clamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - exit, 0L, int.MaxValue);
        return UnityWebRequest.Post(url + "/resume", "{\"away_seconds\":" + seconds + "}", "application/json");
    }

    // Keep retries tied to the same player until the next game launch.
    [NonSerialized] private string sessionToken;

    private bool SetAuthorization(UnityWebRequest request, out string error)
    {
        if (!Uri.TryCreate(request.url, UriKind.Absolute, out Uri address) ||
            (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps) ||
            (address.Host != "localhost" && address.Host != "127.0.0.1" && address.Host != "[::1]") ||
            address.Port != 8080 || address.UserInfo.Length != 0)
        {
            error = "Player authentication requires the local API on port 8080.";
            return false;
        }

        // A redirect must never forward the session token to a different host.
        request.redirectLimit = 0;
        if (!LoadSession())
        {
            error = "Missing or invalid player session. See backend/README.md.";
            return false;
        }
        request.SetRequestHeader("Authorization", "Bearer " + sessionToken);
        error = null;
        return true;
    }

    private bool LoadSession()
    {
        if (sessionToken != null) return true;
        string token = Environment.GetEnvironmentVariable("TEAMWAPE_PLAYER_TOKEN");
#if UNITY_EDITOR
        if (string.IsNullOrWhiteSpace(token))
            token = ReadEditorToken();
#endif
        if (token == null || !System.Text.RegularExpressions.Regex.IsMatch(token, @"\A[a-f0-9]{64}\z"))
            return false;

        // Separate local exit times without persisting the bearer credential.
        using var sha = System.Security.Cryptography.SHA256.Create();
        byte[] key = sha.ComputeHash(Encoding.UTF8.GetBytes("TeamWape.Exit." + token));
        exitKey = "TeamWape.LastExitUtc." + BitConverter.ToString(key, 0, 12);
        sessionToken = token;
        return true;
    }

#if UNITY_EDITOR
    private static string ReadEditorToken()
    {
        string path = Path.Combine(Application.dataPath, "..", "backend", ".env.editor-token");
        try
        {
            return File.ReadAllText(path).Trim();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        return null;
    }
#endif

    private IEnumerator GetPlayer()
    {
        bool recovering = retryPlayerLoad;
        retryPlayerLoad = false;
        playerRequestInProgress = true;
        if (!IsPlayerLoaded)
            SetProgressStatus("Loading player...");

        string error = null;
        bool retryable = false;
        int requestVersion = absenceVersion;
        bool resuming = resumePending;
        bool restore = false;
        using (UnityWebRequest request = PlayerRequest(resuming))
        {
            request.timeout = 10;
            if (SetAuthorization(request, out error))
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        PlayerResponse result = JsonUtility.FromJson<PlayerResponse>(request.downloadHandler.text);
                        if (result != null && result.status == "ok" && IsValidSnapshot(result.player))
                        {
                            journal = new AutosaveJournal(result.player.save_id);
                            restore = !IsPlayerLoaded && journal.TryRead(out _, out _);
                            if (!restore) ApplyPlayer(result.player);
                            if (resuming && !away && requestVersion == absenceVersion)
                            {
                                resumePending = false;
                                PlayerPrefs.DeleteKey(exitKey);
                                PlayerPrefs.Save();
                                pendingSummary = result.player.offline;
                            }
                            if (!restore && pendingSummary != null)
                            {
                                OfflineSummaryUI.Show(pendingSummary);
                                pendingSummary = null;
                            }
                            nextActivity = Time.unscaledTime + 30f;
                        }
                        else
                        {
                            error = "Invalid player response";
                            retryable = true;
                        }
                    }
                    catch (Exception e)
                    {
                        error = "Could not read player data";
                        retryable = true;
                        Debug.LogWarning("[API] " + e.Message);
                    }
                }
                else
                {
                    error = ReadApiError(request);
                    retryable = IsTransientFailure(request);
                }
            }
        }
        if (restore && error == null)
        {
            yield return RestorePending();
            playerRequestInProgress = false;
            if (!sessionRejected) RefreshPlayer();
            yield break;
        }
        playerRequestInProgress = false;
        if (error != null)
        {
            refreshRequested = false;
            retryPlayerLoad = retryable;
            nextRecoveryTime = Time.unscaledTime + RecoveryInterval;
            SetProgressStatus(retryable ? "Player sync unavailable. Reconnecting..." : error);
            Debug.LogWarning("[API] Player sync failed: " + error);
        }
        else
        {
            if (recovering && !HasPendingWave)
                SetProgressStatus(null);
            if (refreshRequested && !HasPendingWave)
                RefreshPlayer();
        }
    }

    // A previous process may have stopped before or after the server committed.
    // Reuse the exact request, then load fresh balances instead of an old receipt.
    private IEnumerator RestorePending()
    {
        SetProgressStatus("Restoring interrupted save...");
        while (!sessionRejected && journal.TryRead(out string path, out string body))
        {
            yield return SendAction<ApiActionStatus>(path, body, (_, result) => result.status == "ok",
                _ => journal.Complete(path),
                message =>
                {
                    if (sessionRejected)
                    {
                        SetProgressStatus(message);
                        return;
                    }
                    journal.Complete(path);
                    Debug.LogWarning("[API] Interrupted save rejected: " + message);
                });
        }
    }

    private static bool IsValidSnapshot(PlayerData player)
    {
        return player != null && Guid.TryParse(player.save_id, out _) && player.id > 0 && player.resort_level > 0 && player.current_day > 0 &&
            player.coins >= 0 && player.gems >= 0 && player.resources >= 0 &&
            player.current_xp >= 0 && player.total_xp >= player.current_xp &&
            player.last_completed_wave >= 0 && player.resort_rating >= 0f && player.resort_rating <= 100f &&
            player.guest_satisfaction >= 0f && player.guest_satisfaction <= 100f &&
            player.inventory != null && player.buildings != null &&
            player.workers != null && player.workers.Length > 0 &&
            player.unlocked_areas != null && player.service_boosts != null &&
            player.productions != null && player.conversion_rates != null;
    }

    private void ApplyPlayer(PlayerData player)
    {
        savedDay = player.current_day;
        LastCompletedWave = player.last_completed_wave;
        ResortProgressionManager progression = FindFirstObjectByType<ResortProgressionManager>();
        if (progression != null)
            progression.LoadFromServer(player.resort_level, player.current_xp, player.total_xp);

        PlayerCoinsManager coins = FindFirstObjectByType<PlayerCoinsManager>();
        if (coins != null) coins.LoadFromServer(player.coins);
        PlayerGemsManager gems = FindFirstObjectByType<PlayerGemsManager>();
        if (gems != null) gems.LoadFromServer(player.gems);
        FindFirstObjectByType<ResortRatingManager>()?.LoadFromServer(player.resort_rating);
        FindFirstObjectByType<ResortUnlockManager>()?.RefreshFromServer();

        foreach (var area in FindObjectsByType<ResortAreaPurchase>(FindObjectsSortMode.None))
            area.LoadFromServer(player.unlocked_areas);
        LoadBuildings(player.buildings, player.productions);
        LoadProduction(player.productions);
        PlayerResourcesManager resources = FindFirstObjectByType<PlayerResourcesManager>();
        resources?.LoadConversionRates(player.conversion_rates);
        PlayerIngredientInventory.Instance?.LoadFromServer(player.inventory);
        resources?.LoadFromServer(player.resources);
        if (!IsPlayerLoaded)
        {
            WaveManager.Instance?.LoadFromServer(LastCompletedWave);
            DayStateManager.Instance?.LoadFromServer(player.current_day);
        }
        else
        {
            WaveManager wave = WaveManager.Instance;
            DayStateManager day = DayStateManager.Instance;
            if (!HasPendingWave && wave != null && !wave.IsWaveActive && day != null &&
                day.IsActivePhase && LastCompletedWave > wave.CurrentWave)
            {
                wave.LoadFromServer(LastCompletedWave);
                if (player.current_day > day.CurrentDay)
                    day.LoadFromServer(player.current_day);
            }
        }
        GuestSatisfactionManager.Instance?.RestoreScore(player.save_id, player.current_day,
            player.last_completed_wave, player.guest_satisfaction);
        LoadStaffing(player);
        if (!IsPlayerLoaded)
        {
            IsPlayerLoaded = true;
            SetProgressStatus(null);
        }
        Debug.Log("[API] Player data loaded successfully.");
    }

    private static void LoadStaffing(PlayerData player)
    {
        var workers = FindObjectsByType<WorkerData>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var buildings = FindObjectsByType<WorkerAssignment>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        // Free old slots first so transfers and swaps never duplicate a worker.
        foreach (var worker in workers)
        {
            var saved = Array.Find(player.workers, w => w.worker_key == worker.WorkerKey);
            if (saved == null) continue;
            worker.LoadFromServer(saved.performance_level);
            foreach (var building in buildings)
                if (building.AssignmentKey != saved.building_key)
                    building.RemoveWorker(worker);
        }

        foreach (var building in buildings)
        {
            foreach (var saved in player.workers)
            {
                if (saved.building_key != building.AssignmentKey) continue;
                var worker = Array.Find(workers, w => w.WorkerKey == saved.worker_key);
                if (worker != null && !building.ContainsWorker(worker)) building.AddWorker(worker);
            }

            var boost = Array.Find(player.service_boosts, b => b.building_key == building.AssignmentKey);
            if (building.TryGetComponent(out ServiceBuilding service))
                service.RestoreServiceState(boost?.used_day ?? -1, boost?.remaining_seconds ?? 0f);
        }
    }

    private static void LoadProduction(ProductionData[] states)
    {
        var buildings = FindObjectsByType<GardenProduction>();
        foreach (ProductionData state in states)
        {
            if (state == null)
                continue;

            foreach (GardenProduction building in buildings)
            {
                if (state.building_key == building.BuildingKey)
                    building.LoadFromServer(state);
            }
        }
    }

    private void QueueWave(ServicePerformanceTracker.WaveResult result)
    {
        pendingWave = new WaveCompletionRequest
        {
            wave_number = result.waveNumber,
            day_number = result.dayNumber,
            guest_satisfaction = Mathf.Clamp(GuestSatisfactionManager.Instance?.Satisfaction ?? 0f, 0f, 100f)
        };
        float weightedPerformance = 0f;
        foreach (var service in result.serviceResults)
        {
            if (service == null || service.totalRequests <= 0)
                continue;

            pendingWave.total_requests += service.totalRequests;
            pendingWave.successful_requests += Mathf.Clamp(service.successfulRequests, 0, service.totalRequests);
            weightedPerformance += service.performanceScore * service.totalRequests;
        }

        if (pendingWave.total_requests > 0)
            pendingWave.performance = Mathf.Clamp(weightedPerformance / pendingWave.total_requests, 0f, 100f);

        RetryWaveSave();
    }

    public void RetryWaveSave()
    {
        if (!HasPendingWave || IsWaveSaving)
            return;

        if (!journal.TryWrite(AutosaveJournal.Wave, JsonUtility.ToJson(pendingWave)))
        {
            SetProgressStatus("Cannot store wave. Check local storage and retry.");
            return;
        }

        IsWaveSaving = true;
        SetProgressStatus("Saving wave...");
        StartCoroutine(SaveWave(pendingWave));
    }

    private IEnumerator SaveWave(WaveCompletionRequest wave)
    {
        while (playerRequestInProgress || actionRequestInProgress)
            yield return null;

        actionRequestInProgress = true;
        try
        {
            yield return SendAction<WaveCompletionResponse>(
                AutosaveJournal.Wave,
                JsonUtility.ToJson(wave),
                (_, response) => response.status == "ok" && response.wave_number == wave.wave_number,
                ApplyWaveCompletion,
                HandleWaveSaveError
            );
        }
        finally
        {
            actionRequestInProgress = false;
        }
        if (!HasPendingWave)
            RefreshPlayer();
    }

    private void ApplyWaveCompletion(WaveCompletionResponse result)
    {
        savedDay = pendingWave.day_number + 1;
        journal.Complete(AutosaveJournal.Wave);
        LastCompletedWave = result.wave_number;
        FindFirstObjectByType<PlayerCoinsManager>()?.LoadFromServer(result.coins);
        FindFirstObjectByType<ResortProgressionManager>()?.LoadFromServer(
            result.resort_level, result.current_xp, result.total_xp);
        FindFirstObjectByType<ResortRatingManager>()?.LoadFromServer(result.resort_rating);
        FindFirstObjectByType<ResortUnlockManager>()?.RefreshFromServer();

        pendingWave = null;
        IsWaveSaving = false;
        SetProgressStatus(null);
        OnWaveSaved?.Invoke(result);
    }

    private void HandleWaveSaveError(string error)
    {
        IsWaveSaving = false;
        if (!sessionRejected) journal.Complete(AutosaveJournal.Wave);
        SetProgressStatus(sessionRejected ? error : "Wave save failed. Press Next Day to retry.");
        Debug.LogWarning("[API] Wave save failed: " + error);
    }

    private void SetProgressStatus(string status)
    {
        ProgressStatus = status;
        OnProgressStatusChanged?.Invoke();
    }

    private void OnDestroy()
    {
        simulation.Release();
        if (performanceTracker != null)
            performanceTracker.OnWaveResultStored -= QueueWave;
    }

    private void LoadBuildings(PlayerBuildingData[] serverBuildings, ProductionData[] productions)
    {
        if (serverBuildings == null) return;
        var upgrades = new Dictionary<string, BuildingUpgrade>(StringComparer.Ordinal);
        foreach (BuildingUpgrade building in FindObjectsByType<BuildingUpgrade>(FindObjectsSortMode.None))
        {
            if (string.IsNullOrWhiteSpace(building.BuildingKey)) continue;
            if (!upgrades.TryAdd(building.BuildingKey, building))
                Debug.LogError("[API] Duplicate upgrade building key: " + building.BuildingKey);
        }


        var repairs = new Dictionary<string, BuildingRepair>(StringComparer.Ordinal);

        foreach (BuildingRepair building in
            FindObjectsByType<BuildingRepair>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string key = building.BuildingKey;

            if (string.IsNullOrWhiteSpace(key))
            {
                Debug.LogWarning(
                    "[API] BuildingRepair has no building key: " +
                    building.gameObject.name
                );
                continue;
            }

            if (repairs.TryGetValue(key, out BuildingRepair existing))
            {
                Debug.LogError(
                    "[API] Duplicate repair building key: " + key +
                    " | First: " + existing.gameObject.name +
                    " | Duplicate: " + building.gameObject.name
                );

                continue;
            }

            repairs.Add(key, building);
        }


        foreach (PlayerBuildingData state in serverBuildings)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.building_key)) continue;
            // Apply repair FIRST, so upgrade visuals can use its repaired state.
            if (repairs.TryGetValue(state.building_key, out BuildingRepair repair))
            {
                // Locked island buildings have not run Awake yet. The unlock
                // response activates the area before reloading building state.
                if (!repair.gameObject.activeInHierarchy) continue;
                repair.LoadFromServer(state);
            }
            if (upgrades.TryGetValue(state.building_key, out BuildingUpgrade upgrade))
                upgrade.LoadFromServer(state);
            // Production buildings are applied separately by LoadProduction.
            if (!repairs.ContainsKey(state.building_key) && !upgrades.ContainsKey(state.building_key) &&
                !Array.Exists(productions ?? Array.Empty<ProductionData>(),
                    item => item != null && item.building_key == state.building_key))
                Debug.LogWarning("[API] Building not found in scene: " + state.building_key);
        }
    }

    public void RequestBuildingUpgrade(string key, Action<BuildingUpgradeResponse> ok, Action<string> fail)
    {
        PostBuildingAction("/api/buildings/upgrade", key, ok, fail);
    }

    public void RequestBuildingSkip(string key, Action<BuildingSkipResponse> ok, Action<string> fail)
    {
        PostBuildingAction("/api/buildings/skip-upgrade", key, ok, fail);
    }

    public void RequestBuildingRepair(string key, Action<BuildingRepairStartResponse> ok, Action<string> fail)
    {
        PostBuildingAction("/api/buildings/repair", key, ok, fail);
    }

    public void RequestBuildingRepairSkip(string key, Action<BuildingRepairSkipResponse> ok, Action<string> fail)
    {
        PostBuildingAction("/api/buildings/skip-repair", key, ok, fail);
    }

    private void PostBuildingAction<T>(string endpoint, string key, Action<T> ok, Action<string> fail)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            fail?.Invoke("Building key is missing");
            return;
        }
        string body = JsonUtility.ToJson(new BuildingUpgradeRequest
        {
            building_key = key,
            request_id = Guid.NewGuid().ToString("N"),
        });
        StartCoroutine(SavePlayerAction<T>(endpoint, body, (json, _) =>
        {
            ApiActionStatus status = JsonUtility.FromJson<ApiActionStatus>(json);
            return status != null && status.status == "ok" && status.building_key == key;
        }, ok, fail, waitForSnapshot: false));
    }

    public void RequestProductionCollect(string key, Action done, Action<string> fail)
    {
        PostBuildingKeyAction("/api/production/collect", key, done, fail);
    }

    public void RequestProductionUpgrade(string key, Action done, Action<string> fail)
    {
        PostBuildingKeyAction("/api/production/upgrade", key, done, fail);
    }

    public void RequestIngredientConversion(IngredientType ingredient, Action done, Action<string> fail)
    {
        string body = JsonUtility.ToJson(new IngredientConversionRequest
        {
            ingredient_type = (int)ingredient,
            request_id = Guid.NewGuid().ToString("N"),
        });
        PostPlayerAction("/api/inventory/convert", body, done, fail);
    }

    [Serializable]
    private class WorkerRequest
    {
        public string worker_key;
        public string request_id = Guid.NewGuid().ToString("N");
    }

    [Serializable]
    private class TransferRequest : WorkerRequest
    {
        public string building_key;
    }

    [Serializable]
    private class AreaRequest
    {
        public string area_key;
        public string request_id = Guid.NewGuid().ToString("N");
    }

    [Serializable]
    private class NextDayRequest
    {
        public int day_number;
        public string request_id = Guid.NewGuid().ToString("N");
    }

    public void StartNextDay(int day, Action<int> started)
    {
        if (!CanSendPlayerAction) return;
        // Wave completion already advanced the server day and awarded progression.
        if (savedDay > day)
        {
            started(savedDay);
            return;
        }
        var body = new NextDayRequest { day_number = day };
        PostPlayerAction("/api/player/next-day", JsonUtility.ToJson(body), () =>
        {
            savedDay = Math.Max(savedDay, day + 1);
            started(savedDay);
        }, null);
    }

    public void UpgradeWorker(string worker)
    {
        var body = new WorkerRequest { worker_key = worker };
        PostPlayerAction("/api/workers/upgrade", JsonUtility.ToJson(body), null, null);
    }

    public void TransferWorker(string worker, string building, Action done)
    {
        var body = new TransferRequest { worker_key = worker, building_key = building };
        PostPlayerAction("/api/workers/transfer", JsonUtility.ToJson(body), done, null);
    }

    public void UnlockArea(string area, Action finished)
    {
        var body = new AreaRequest { area_key = area };
        PostPlayerAction("/api/areas/unlock", JsonUtility.ToJson(body), finished, _ => finished());
    }

    public void BoostService(string building)
    {
        PostBuildingKeyAction("/api/services/boost", building, null, null);
    }

    private void PostBuildingKeyAction(string endpoint, string key, Action done, Action<string> fail)
    {
        string body = JsonUtility.ToJson(new BuildingUpgradeRequest
        {
            building_key = key,
            request_id = Guid.NewGuid().ToString("N"),
        });
        PostPlayerAction(endpoint, body, done, fail);
    }

    private void PostPlayerAction(string endpoint, string body, Action done, Action<string> fail)
    {
        StartCoroutine(SavePlayerAction<ApiActionStatus>(
            endpoint, body, (_, result) => result.status == "ok",
            _ => done?.Invoke(), fail, waitForSnapshot: true));
    }

    private IEnumerator SavePlayerAction<T>(string endpoint, string body, Func<string, T, bool> isValid,
        Action<T> ok, Action<string> fail, bool waitForSnapshot)
        where T : class
    {
        if (!CanSendPlayerAction || !journal.TryWrite(endpoint, body))
        {
            string reason = CanSendPlayerAction ? "Cannot store action. Check local storage." : "Player sync in progress.";
            if (CanSendPlayerAction) SetProgressStatus(reason);
            fail?.Invoke(reason);
            yield break;
        }

        actionRequestInProgress = true;
        bool refreshed = false;
        T savedResult = null;
        SetProgressStatus("Saving action...");
        try
        {
            yield return SendAction(endpoint, body, isValid, result =>
            {
                SetProgressStatus(null);
                journal.Complete(endpoint);
                savedResult = result;
                if (!waitForSnapshot)
                    ok?.Invoke(result);
            }, error =>
            {
                if (!sessionRejected) journal.Complete(endpoint);
                SetProgressStatus(error);
                fail?.Invoke(error);
            });

            if (waitForSnapshot && savedResult != null)
            {
                refreshRequested = false;
                yield return GetPlayer();
                refreshed = true;
                ok?.Invoke(savedResult);
            }
        }
        finally
        {
            actionRequestInProgress = false;
        }

        // A replayed receipt describes the original operation. Always fetch current balances and timers.
        if (sessionRejected) yield break;
        if (!refreshed || refreshRequested)
            RefreshPlayer();
    }

    private IEnumerator SendAction<T>(string endpoint, string body, Func<string, T, bool> isValid,
        Action<T> ok, Action<string> fail)
        where T : class
    {
        for (int attempt = 1; ; attempt++)
        {
            while (away) yield return null;
            string error;
            bool retryable;
            using (UnityWebRequest request = new UnityWebRequest(baseUrl.TrimEnd('/') + endpoint, "POST"))
            {
                request.timeout = 10;
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                if (!SetAuthorization(request, out error))
                {
                    sessionRejected = true;
                    fail?.Invoke(error);
                    yield break;
                }
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    T result = ParseActionResponse(request.downloadHandler.text, isValid);
                    if (result != null)
                    {
                        ok?.Invoke(result);
                        yield break;
                    }
                    error = "Invalid API response";
                    retryable = true;
                }
                else
                {
                    error = ReadApiError(request);
                    sessionRejected = request.responseCode == 401;
                    retryable = IsTransientFailure(request);
                }
            }

            if (!retryable)
            {
                fail?.Invoke(error);
                yield break;
            }
            if (attempt == FastRetryAttempts)
                SetProgressStatus("Save interrupted. Reconnecting...");
            yield return new WaitForSecondsRealtime(attempt < FastRetryAttempts ? attempt : RecoveryInterval);
        }
    }

    private static T ParseActionResponse<T>(string json, Func<string, T, bool> isValid) where T : class
    {
        try
        {
            T response = JsonUtility.FromJson<T>(json);
            return response != null && isValid(json, response) ? response : null;
        }
        catch (Exception error)
        {
            Debug.LogWarning("[API] Invalid action response: " + error.Message);
            return null;
        }
    }

    private static bool IsTransientFailure(UnityWebRequest request)
    {
        return request.result == UnityWebRequest.Result.ConnectionError ||
            request.result == UnityWebRequest.Result.DataProcessingError ||
            request.responseCode == 408 || request.responseCode == 429 || request.responseCode >= 500;
    }

    private static string ReadApiError(UnityWebRequest request)
    {
        if (request.responseCode == 401)
            return "Player session rejected. Renew the session and restart the game.";
        string message = "HTTP " + request.responseCode + ": " + request.error;
        try
        {
            ApiErrorResponse error = JsonUtility.FromJson<ApiErrorResponse>(request.downloadHandler.text);
            if (error != null && !string.IsNullOrWhiteSpace(error.message)) return error.message;
        }
        catch (Exception) { }
        return message;
    }
}

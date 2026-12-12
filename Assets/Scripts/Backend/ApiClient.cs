using System;
using System.Collections;
using System.Collections.Generic;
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
public class PlayerData
{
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
    public PlayerInventoryData[] inventory;
    public PlayerBuildingData[] buildings;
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

    private bool playerRequestInProgress;
    private bool refreshRequested;
    private ServicePerformanceTracker performanceTracker;
    private WaveCompletionRequest pendingWave;

    public bool IsPlayerLoaded { get; private set; }
    public bool IsWaveSaving { get; private set; }
    public bool HasPendingWave => pendingWave != null;
    public int LastCompletedWave { get; private set; }
    public string ProgressStatus { get; private set; }
    public event Action OnProgressStatusChanged;
    public event Action<WaveCompletionResponse> OnWaveSaved;

    private void Start()
    {
        performanceTracker = FindFirstObjectByType<ServicePerformanceTracker>();
        if (performanceTracker != null)
            performanceTracker.OnWaveResultStored += QueueWave;

        RefreshPlayer();
    }

    public void RefreshPlayer()
    {
        if (playerRequestInProgress || HasPendingWave)
        {
            refreshRequested = true;
            return;
        }
        StartCoroutine(GetPlayer());
    }

    private bool SetAuthorization(UnityWebRequest request)
    {
#if UNITY_EDITOR
        string demoToken = Environment.GetEnvironmentVariable("DEMO_API_TOKEN");
        if (string.IsNullOrWhiteSpace(demoToken))
        {
            Debug.LogError("[API] DEMO_API_TOKEN environment variable is missing.");
            return false;
        }
        request.SetRequestHeader("Authorization", "Bearer " + demoToken);
        return true;
#else
        Debug.LogError("[API] Demo authentication is available only in the Unity Editor.");
        return false;
#endif
    }

    private IEnumerator GetPlayer()
    {
        playerRequestInProgress = true;
        if (!IsPlayerLoaded)
            SetProgressStatus("Loading player...");

        using (UnityWebRequest request = UnityWebRequest.Get(baseUrl.TrimEnd('/') + "/api/player"))
        {
            request.timeout = 10;
            if (SetAuthorization(request))
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        PlayerResponse result = JsonUtility.FromJson<PlayerResponse>(request.downloadHandler.text);
                        if (result != null && result.status == "ok" && result.player != null)
                            ApplyPlayer(result.player);
                        else
                            Debug.LogError("[API] Invalid player response.");
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("[API] Could not process player data: " + e.Message);
                    }
                }
                else
                {
                    Debug.LogError("[API] Player request failed: " + ReadApiError(request));
                }
            }
        }
        playerRequestInProgress = false;
        if (!IsPlayerLoaded)
            SetProgressStatus("Player load failed. Press End Day to retry.");

        if (refreshRequested && !HasPendingWave)
        {
            refreshRequested = false;
            RefreshPlayer();
        }
    }

    private void ApplyPlayer(PlayerData player)
    {
        LastCompletedWave = player.last_completed_wave;
        ResortProgressionManager progression = FindFirstObjectByType<ResortProgressionManager>();
        if (progression != null)
            progression.LoadFromServer(player.resort_level, player.current_xp, player.total_xp);

        PlayerCoinsManager coins = FindFirstObjectByType<PlayerCoinsManager>();
        if (coins != null) coins.LoadFromServer(player.coins);
        PlayerGemsManager gems = FindFirstObjectByType<PlayerGemsManager>();
        if (gems != null) gems.LoadFromServer(player.gems);
        PlayerResourcesManager resources = FindFirstObjectByType<PlayerResourcesManager>();
        if (resources != null) resources.LoadFromServer(player.resources);
        PlayerIngredientInventory inventory = PlayerIngredientInventory.Instance;
        if (inventory != null) inventory.LoadFromServer(player.inventory);
        FindFirstObjectByType<ResortRatingManager>()?.LoadFromServer(player.resort_rating);
        FindFirstObjectByType<ResortUnlockManager>()?.RefreshFromServer();

        LoadBuildings(player.buildings);
        if (!IsPlayerLoaded)
        {
            WaveManager.Instance?.LoadFromServer(LastCompletedWave);
            DayStateManager.Instance?.LoadFromServer(player.current_day);
            IsPlayerLoaded = true;
            SetProgressStatus(null);
        }
        Debug.Log("[API] Player data loaded successfully.");
    }

    private void QueueWave(ServicePerformanceTracker.WaveResult result)
    {
        pendingWave = new WaveCompletionRequest
        {
            wave_number = result.waveNumber,
            day_number = result.dayNumber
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

        IsWaveSaving = true;
        SetProgressStatus("Saving wave...");
        StartCoroutine(SaveWave(pendingWave));
    }

    private IEnumerator SaveWave(WaveCompletionRequest wave)
    {
        while (playerRequestInProgress)
            yield return null;

        yield return SendAction<WaveCompletionResponse>(
            "/api/waves/complete",
            JsonUtility.ToJson(wave),
            (_, response) => response.status == "ok" && response.wave_number == wave.wave_number,
            ApplyWaveCompletion,
            HandleWaveSaveError
        );
    }

    private void ApplyWaveCompletion(WaveCompletionResponse result)
    {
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

        refreshRequested = false;
        RefreshPlayer();
    }

    private void HandleWaveSaveError(string error)
    {
        IsWaveSaving = false;
        SetProgressStatus("Wave save failed. Press Next Day to retry.");
        Debug.LogWarning("[API] Wave save failed: " + error);
    }

    private void SetProgressStatus(string status)
    {
        ProgressStatus = status;
        OnProgressStatusChanged?.Invoke();
    }

    private void OnDestroy()
    {
        if (performanceTracker != null)
            performanceTracker.OnWaveResultStored -= QueueWave;
    }

    private void LoadBuildings(PlayerBuildingData[] serverBuildings)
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
            FindObjectsByType<BuildingRepair>(FindObjectsSortMode.None))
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
                repair.LoadFromServer(state);
            if (upgrades.TryGetValue(state.building_key, out BuildingUpgrade upgrade))
                upgrade.LoadFromServer(state);
            if (!repairs.ContainsKey(state.building_key) && !upgrades.ContainsKey(state.building_key))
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
        string body = JsonUtility.ToJson(new BuildingUpgradeRequest { building_key = key });
        StartCoroutine(SendAction(endpoint, body, (json, _) =>
        {
            ApiActionStatus status = JsonUtility.FromJson<ApiActionStatus>(json);
            return status != null && status.status == "ok" && status.building_key == key;
        }, ok, fail));
    }

    private IEnumerator SendAction<T>(string endpoint, string body, Func<string, T, bool> isValid,
        Action<T> ok, Action<string> fail)
        where T : class
    {
        using (UnityWebRequest request = new UnityWebRequest(baseUrl.TrimEnd('/') + endpoint, "POST"))
        {
            request.timeout = 10;
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            if (!SetAuthorization(request))
            {
                fail?.Invoke("API authentication unavailable");
                yield break;
            }
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                fail?.Invoke(ReadApiError(request));
                yield break;
            }
            T result;
            try
            {
                string json = request.downloadHandler.text;
                result = JsonUtility.FromJson<T>(json);
                if (result == null || !isValid(json, result))
                {
                    fail?.Invoke("Invalid API response");
                    yield break;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[API] Invalid action response: " + e.Message);
                fail?.Invoke("Invalid API response");
                yield break;
            }
            ok?.Invoke(result);
        }
    }

    private static string ReadApiError(UnityWebRequest request)
    {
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

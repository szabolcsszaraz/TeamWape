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

public class ApiClient : MonoBehaviour
{
    [Header("Backend Configuration")]
    [SerializeField] private string baseUrl = "http://localhost:8080";

    private bool playerRequestInProgress;
    private bool refreshRequested;

    private void Start()
    {
        RefreshPlayer();
    }

    public void RefreshPlayer()
    {
        if (playerRequestInProgress)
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
        using (UnityWebRequest request = UnityWebRequest.Get(baseUrl.TrimEnd('/') + "/api/player"))
        {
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
        if (refreshRequested)
        {
            refreshRequested = false;
            RefreshPlayer();
        }
    }

    private void ApplyPlayer(PlayerData player)
    {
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
        DayStateManager days = DayStateManager.Instance;
        if (days != null) days.LoadFromServer(player.current_day);

        LoadBuildings(player.buildings);
        Debug.Log("[API] Player data loaded successfully.");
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
        StartCoroutine(SendBuildingAction(endpoint, key, ok, fail));
    }

    private IEnumerator SendBuildingAction<T>(string endpoint, string key, Action<T> ok, Action<string> fail)
        where T : class
    {
        string body = JsonUtility.ToJson(new BuildingUpgradeRequest { building_key = key });
        using (UnityWebRequest request = new UnityWebRequest(baseUrl.TrimEnd('/') + endpoint, "POST"))
        {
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
            try
            {
                T result = JsonUtility.FromJson<T>(request.downloadHandler.text);
                ApiActionStatus status = JsonUtility.FromJson<ApiActionStatus>(request.downloadHandler.text);
                if (result == null || status == null || status.status != "ok" ||
                    status.building_key != key)
                {
                    fail?.Invoke("Invalid API response");
                    yield break;
                }
                ok?.Invoke(result);
            }
            catch (Exception e)
            {
                Debug.LogError("[API] Invalid action response: " + e.Message);
                fail?.Invoke("Invalid API response");
            }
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

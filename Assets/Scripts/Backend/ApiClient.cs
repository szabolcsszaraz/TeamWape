
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class PlayerInventoryData
{
    public int ingredient_type;
    public int amount;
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
}

[Serializable]
public class PlayerResponse
{
    public string status;
    public PlayerData player;
}

public class ApiClient : MonoBehaviour
{
    [Header("Backend Configuration")]
    [SerializeField]
    private string baseUrl = "http://localhost:8080";

    private void Start()
    {
        StartCoroutine(GetPlayer());
    }

    private IEnumerator GetPlayer()
    {
        string url = baseUrl.TrimEnd('/') + "/api/player";

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError(
                    "[API] Player request failed: " + request.error
                );
                yield break;
            }

            PlayerResponse response;

            try
            {
                response = JsonUtility.FromJson<PlayerResponse>(
                    request.downloadHandler.text
                );
            }
            catch (Exception e)
            {
                Debug.LogError(
                    "[API] Invalid JSON response: " + e.Message
                );
                yield break;
            }

            if (response == null ||
                response.status != "ok" ||
                response.player == null)
            {
                Debug.LogError("[API] Invalid player response");
                yield break;
            }

            PlayerData player = response.player;

            Debug.Log("[API] Player ID: " + player.id);
            Debug.Log("[API] Coins: " + player.coins);
            Debug.Log("[API] Gems: " + player.gems);
            Debug.Log("[API] Resources: " + player.resources);

            // Load Resort Level and XP from MariaDB.
            ResortProgressionManager progressionManager =
                FindFirstObjectByType<ResortProgressionManager>();

            if (progressionManager == null)
            {
                Debug.LogError(
                    "[API] ResortProgressionManager not found!"
                );
            }
            else
            {
                progressionManager.LoadFromServer(
                    player.resort_level,
                    player.current_xp,
                    player.total_xp
                );
            }

            // Load Coins from MariaDB.
            PlayerCoinsManager coinsManager =
                FindFirstObjectByType<PlayerCoinsManager>();

            if (coinsManager == null)
            {
                Debug.LogError(
                    "[API] PlayerCoinsManager not found!"
                );
            }
            else
            {
                coinsManager.LoadFromServer(player.coins);
            }

            // Load Gems from MariaDB.
            PlayerGemsManager gemsManager =
                FindFirstObjectByType<PlayerGemsManager>();

            if (gemsManager == null)
            {
                Debug.LogError(
                    "[API] PlayerGemsManager not found!"
                );
            }
            else
            {
                gemsManager.LoadFromServer(player.gems);
            }

            // Load Resources from MariaDB.
            PlayerResourcesManager resourcesManager =
                FindFirstObjectByType<PlayerResourcesManager>();

            if (resourcesManager == null)
            {
                Debug.LogError(
                    "[API] PlayerResourcesManager not found!"
                );
            }
            else
            {
                resourcesManager.LoadFromServer(player.resources);
            }

            // SCRUM-132: Load inventory from MariaDB.
            PlayerIngredientInventory inventory =
                PlayerIngredientInventory.Instance;

            if (inventory == null)
            {
                Debug.LogError(
                    "[API] PlayerIngredientInventory not found!"
                );
            }
            else
            {
                inventory.LoadFromServer(player.inventory);
            }


            // SCRUM-132: Load current day from MariaDB.
            DayStateManager dayManager =
                DayStateManager.Instance;

            if (dayManager == null)
            {
                Debug.LogError("[API] DayStateManager not found!");
            }
            else
            {
                dayManager.LoadFromServer(player.current_day);
            }

            Debug.Log("[API] Player data loaded successfully.");

            // Inventory and current day will be connected later.
        }
    }
}

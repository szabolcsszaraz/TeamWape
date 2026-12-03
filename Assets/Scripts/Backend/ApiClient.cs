using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public class ApiClient : MonoBehaviour
{
    [Header("Backend Configuration")]
    [SerializeField]
    private string baseUrl = "http://localhost:8080";

    private void Start()
    {
        StartCoroutine(CheckBackendHealth());
    }

    private IEnumerator CheckBackendHealth()
    {
        string url = baseUrl.TrimEnd('/') + "/api/health";

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("[API] Connection failed: " + request.error);
                yield break;
            }

            Debug.Log("[API] Backend response: " + request.downloadHandler.text);
        }
    }
}

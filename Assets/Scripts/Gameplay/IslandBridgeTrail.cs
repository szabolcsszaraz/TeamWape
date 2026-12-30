using System.Linq;
using UnityEngine;

// Lives under SecondIslandUnlock/UnlockedContent with the bridge and its NavMeshLink.
public sealed class IslandBridgeTrail : MonoBehaviour
{
    [SerializeField] private Terrain island;
    private TerrainData original;
    private TerrainData painted;
    private TerrainCollider ground;

    private void OnEnable()
    {
        if (island == null || island.terrainData == null) return;

        // Never paint a player's unlock into the shared terrain asset.
        original = island.terrainData;
        painted = Instantiate(original);
        Paint(IslandWalkways.Approach(false).ToArray());
        Paint(IslandWalkways.Approach(true).ToArray());
        ground = island.GetComponent<TerrainCollider>();
        island.terrainData = painted;
        if (ground != null && ground.terrainData == original) ground.terrainData = painted;
    }

    private void OnDisable()
    {
        if (painted == null) return;
        if (island != null && island.terrainData == painted) island.terrainData = original;
        if (ground != null && ground.terrainData == painted) ground.terrainData = original;
        Destroy(painted);
        painted = null;
    }

    private void Paint(Vector2[] path)
    {
        const float radius = 0.39f;
        const float feather = 0.12f;
        Vector3 origin = island.transform.position;
        float dx = painted.size.x / painted.alphamapWidth;
        float dz = painted.size.z / painted.alphamapHeight;
        int left = Mathf.FloorToInt((path.Min(p => p.x) - origin.x - 0.6f) / dx);
        int bottom = Mathf.FloorToInt((path.Min(p => p.y) - origin.z - 0.6f) / dz);
        int width = Mathf.CeilToInt((path.Max(p => p.x) - origin.x + 0.6f) / dx) - left;
        int height = Mathf.CeilToInt((path.Max(p => p.y) - origin.z + 0.6f) / dz) - bottom;
        var weights = painted.GetAlphamaps(left, bottom, width, height);
        for (int z = 0; z < height; z++)
        for (int x = 0; x < width; x++)
        {
            var point = new Vector2(origin.x + (left + x + .5f) * dx,
                                    origin.z + (bottom + z + .5f) * dz);
            float distance = float.PositiveInfinity;
            for (int i = 1; i < path.Length; i++)
            {
                Vector2 line = path[i] - path[i - 1];
                float t = Mathf.Clamp01(Vector2.Dot(point - path[i - 1], line) / line.sqrMagnitude);
                distance = Mathf.Min(distance, Vector2.Distance(point, path[i - 1] + t * line));
            }

            // ResortIslands uses sand in layer zero. Keep the existing beach and terrace.
            float sand = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(radius - feather, radius + feather, distance));
            if (sand <= weights[z, x, 0]) continue;
            float scale = (1 - sand) / (1 - weights[z, x, 0]);
            for (int layer = 1; layer < painted.alphamapLayers; layer++)
                weights[z, x, layer] *= scale;
            weights[z, x, 0] = sand;
        }
        painted.SetAlphamaps(left, bottom, weights);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Junctions and bends along the painted paths in SampleScene (world XZ).
public static class IslandWalkways
{
    private const int BridgeStart = 16;
    private const int BridgeEnd = 17;

    // Each branch points back toward the central junction.
    private static readonly (float x, float z, int parent)[] nodes =
    {
        (27.7f, 26.15f, -1),
        (24.5f, 26.85f, 0), // bar
        (30.45f, 26.75f, 0),
        (30.6f, 28.35f, 2), // pool
        (32f, 26.9f, 2),
        (33.85f, 29.35f, 4), // hotel
        (33.6f, 25.65f, 4),
        (35.1f, 25.25f, 6), // restaurant
        (28.85f, 24.5f, 0),
        (29.15f, 20.23f, 8), // beach lounge
        (26.4f, 24.05f, 0),
        (23.45f, 21.5f, 10), // dock
        (33.35f, 24.5f, 6), // branch beside the restaurant terrace
        (33.9f, 23.45f, 12),
        (35.7f, 23.1f, 13),
        (36.45f, 22.35f, 14),
        (36.9f, 21.6f, 15), // bridge, main island
        (39.05f, 16.25f, BridgeStart),
        (39.7f, 15.46f, BridgeEnd),
        (40.55f, 14.72f, 18), // bungalow entrance
    };

    // Both the trail paint and the guests follow the same bends.
    public static IEnumerable<Vector2> Approach(bool secondIsland)
    {
        int i = secondIsland ? nodes.Length - 1 : BridgeStart;
        int last = secondIsland ? BridgeEnd : 6;
        while (true)
        {
            yield return new Vector2(nodes[i].x, nodes[i].z);
            if (i == last) yield break;
            i = nodes[i].parent;
        }
    }

    private static int Closest(Vector3 position)
    {
        int result = -1;
        // Future destinations anywhere on the small island use its central trail.
        bool across = position.x > 35.2f && position.z < 17.5f;
        float best = across ? float.PositiveInfinity : 2.5f * 2.5f;
        for (int i = 0; i < nodes.Length; i++)
        {
            if ((i >= BridgeEnd) != across) continue;
            var node = nodes[i];
            float distance = new Vector2(node.x - position.x, node.z - position.z).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                result = i;
            }
        }
        return result;
    }

    public static bool Build(Vector3 start, Vector3 end, int mask, List<Vector3> route)
    {
        route.Clear();
        int a = Closest(start), b = Closest(end);
        if (a < 0 || b < 0 || a == b) return false;

        // Parent indices are smaller, so both sides meet at their common junction.
        int split = 0;
        while (true)
        {
            int index = Mathf.Max(a, b);
            var node = nodes[index];
            var point = new Vector3(node.x, 5.4f, node.z);
            if (!NavMesh.SamplePosition(point, out var hit, 1f, mask))
            {
                route.Clear();
                return false;
            }
            if (Vector3.Distance(hit.position, start) > .5f &&
                Vector3.Distance(hit.position, end) > .5f)
            {
                route.Insert(split, hit.position);
                if (a > b) split++;
            }
            if (a == b) break;
            if (a > b) a = node.parent;
            else b = node.parent;
        }
        return route.Count > 0;
    }
}

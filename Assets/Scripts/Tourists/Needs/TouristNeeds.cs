using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class TouristNeeds : MonoBehaviour
{
    [Header("Need Assignment")]
    [SerializeField, Min(1)] private int minNeeds = 1;
    [SerializeField, Min(1)] private int maxNeeds = 3;
    [SerializeField] private bool alwaysNeedsRoom = false;

    [Header("Assigned Needs")]
    [SerializeField]
    private List<GuestNeedType> needs = new();

    private IReadOnlyList<(GuestNeedType NeedType, float Weight)> waveNeedPool;

    public IReadOnlyList<GuestNeedType> Needs => needs;

    public void SetWaveNeedPool(
        IReadOnlyList<(GuestNeedType NeedType, float Weight)> needPool
    )
    {
        waveNeedPool = needPool;
    }

    private void Start()
    {
        GuestNeedsManager needsManager = GuestNeedsManager.Instance;

        if (needsManager == null)
        {
            Debug.LogWarning(
                $"{gameObject.name}: GuestNeedsManager not found!"
            );
            return;
        }

        AssignNeeds(waveNeedPool ?? needsManager.CreateGenerationPool());

        foreach (GuestNeedType needType in needs)
        {
            // Joins the building queue only when the tourist arrives
            // there (see TouristServiceRoute).
            needsManager.ReserveDemand(needType, 1);
        }

        Debug.Log(
            $"{gameObject.name} needs: " +
            string.Join(", ", needs.Select(need => need.ToDisplayName()))
        );
    }

    private void AssignNeeds(
        IReadOnlyList<(GuestNeedType NeedType, float Weight)> needPool
    )
    {
        needs.Clear();

        List<(GuestNeedType NeedType, float Weight)> candidates = new(needPool);

        if (candidates.Count == 0)
        {
            return;
        }

        int needCount = Mathf.Min(
            Random.Range(minNeeds, maxNeeds + 1),
            candidates.Count
        );

        if (alwaysNeedsRoom)
        {
            int roomIndex = candidates.FindIndex(
                candidate => candidate.NeedType == GuestNeedType.Rooms
            );

            if (roomIndex >= 0)
            {
                needs.Add(GuestNeedType.Rooms);
                candidates.RemoveAt(roomIndex);
            }
        }

        while (needs.Count < needCount && candidates.Count > 0)
        {
            int index = PickWeightedIndex(candidates);

            needs.Add(candidates[index].NeedType);
            candidates.RemoveAt(index);
        }
    }

    private static int PickWeightedIndex(
        IReadOnlyList<(GuestNeedType NeedType, float Weight)> candidates
    )
    {
        double totalWeight = 0;
        foreach (var candidate in candidates)
        {
            totalWeight += candidate.Weight;
        }

        double roll = Random.value * totalWeight;
        for (int index = 0; index < candidates.Count - 1; index++)
        {
            roll -= candidates[index].Weight;
            if (roll < 0)
            {
                return index;
            }
        }

        return candidates.Count - 1;
    }

    private void OnValidate()
    {
        if (maxNeeds < minNeeds)
        {
            maxNeeds = minNeeds;
        }
    }
}
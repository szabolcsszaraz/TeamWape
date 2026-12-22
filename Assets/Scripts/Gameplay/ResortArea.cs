using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class ResortArea : MonoBehaviour
{
    [Serializable]
    public class GuestNeedEntry
    {
        [SerializeField] private GuestNeedType needType;

        [Tooltip("Relative selection weight. Zero excludes this need from generation.")]
        [SerializeField, Min(0f)] private float generationWeight = 1f;

        public GuestNeedType NeedType => needType;
        public float GenerationWeight => generationWeight;
    }

    [Tooltip("Enable for areas the player can access from the start.")]
    [SerializeField] private bool startsUnlocked;

    [Header("Guest Needs")]
    [SerializeField] private List<GuestNeedEntry> guestNeeds = new();

    [Header("Runtime State")]
    [SerializeField] private AreaState currentState = AreaState.Locked;

    public AreaState CurrentState => currentState;
    public IReadOnlyList<GuestNeedEntry> GuestNeeds => guestNeeds;

    public event Action<AreaState> OnStateChanged;

    private void Awake()
    {
        currentState = startsUnlocked
            ? AreaState.Unlocked
            : AreaState.Locked;
    }

    public void UpdatePurchaseState(bool requirementsMet, bool canAfford)
    {
        if (currentState == AreaState.Unlocked)
            return;

        if (!requirementsMet)
        {
            SetState(AreaState.Locked);
            return;
        }

        SetState(canAfford ? AreaState.Purchasable : AreaState.Available);
    }

    public void LoadFromServer(bool unlocked)
    {
        if (startsUnlocked || unlocked) MarkPurchased();
        else if (currentState == AreaState.Unlocked) SetState(AreaState.Locked);
    }

    public void MarkPurchased()
    {
        SetState(AreaState.Unlocked);
    }

    private void SetState(AreaState nextState)
    {
        if (currentState == nextState)
            return;

        currentState = nextState;
        OnStateChanged?.Invoke(currentState);
    }
}
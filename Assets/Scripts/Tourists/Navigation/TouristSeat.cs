using UnityEngine;

// The anchor is a child of the level-specific chair, facing the table or counter.
public sealed class TouristSeat : MonoBehaviour
{
    private TouristNavigation occupant;

    public bool TryReserve(TouristNavigation guest)
    {
        if (!isActiveAndEnabled || occupant != null) return false;
        occupant = guest;
        return true;
    }

    public void Release(TouristNavigation guest)
    {
        if (occupant == guest) occupant = null;
    }
}

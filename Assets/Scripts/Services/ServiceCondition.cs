public enum ServiceLoadState
{
    Normal,
    Overloaded,
    Inactive
}

// Queue pressure is derived from live demand, never from time spent away.
internal static class ServiceCondition
{
    internal static ServiceLoadState Evaluate(bool repaired, bool missingWorkers, int load, int seats)
    {
        if (!repaired || missingWorkers) return ServiceLoadState.Inactive;
        return load > seats ? ServiceLoadState.Overloaded : ServiceLoadState.Normal;
    }
}

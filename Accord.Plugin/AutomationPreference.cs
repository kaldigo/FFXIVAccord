namespace Accord;
internal static class AutomationPreference
{
    internal static string? Match(uint territory) => territory switch
    {
        376 or 431 or 554 or 888 or 1273 or 1313 => "Frontline",
        1032 or 1033 or 1034 or 1058 or 1059 or 1060 or 1116 or 1117 or 1138 or 1139 or 1293 or 1294 or 1357 or 1358 => "Crystalline Conflict",
        _ => null
    };

    internal static AutomaticRunner MatchRunner(bool supported, bool compatible) =>
        supported && compatible ? AutomaticRunner.Wrath : AutomaticRunner.Off;

    internal static bool WaitingForCombatJob(uint job) => job is 0 or (>= 8 and <= 18);

    internal static bool PvPPaused(bool previouslyPaused, bool pvp, bool loading) => pvp || previouslyPaused && loading;

    internal static AutomaticRunner Resolve(bool enabled, AutomaticRunner selected, bool paused = false) =>
        enabled && !paused ? selected : AutomaticRunner.Off;
}

// AutoDuty supplies a start request, not permission for ordinary manual automation.
// Observe an idle run first so reloading during a run cannot undo saved manual off.
internal sealed class AutoDutyStart
{
    private bool armed, running;
    internal bool Observe(bool follow, bool? active)
    {
        if (!follow) { armed = running = false; return false; }
        if (active is null) return false; // An IPC interruption is not a new run.
        if (!active.Value) { armed = true; running = false; return false; }
        bool start = armed && !running;
        running = true;
        return start;
    }
}

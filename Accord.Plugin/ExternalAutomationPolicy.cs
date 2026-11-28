using System;
using System.Collections.Generic;

namespace Accord;

// External callers can request a state, never select an engine or bypass Accord's gates.
internal sealed class ExternalAutomationPolicy
{
    private readonly Dictionary<string, bool> requests = new(StringComparer.Ordinal);
    private AutomaticRunner previousEngine;

    internal bool Observe(AutomaticRunner engine, AutomaticRunner selected, string source, bool enabled)
    {
        if (selected != previousEngine)
        {
            requests.Clear();
            previousEngine = selected;
        }
        if (engine == AutomaticRunner.Off || engine != selected) return false;
        string key = engine + ":" + source;
        if (requests.TryGetValue(key, out bool previous) && previous == enabled) return false;
        // Bounded, without expiring a held request and thereby undoing a manual toggle.
        if (!requests.ContainsKey(key) && requests.Count >= 64)
            throw new InvalidOperationException("Too many external automation sources.");
        requests[key] = enabled;
        return true;
    }

    internal void Forget(AutomaticRunner engine, string source) => requests.Remove(engine + ":" + source);
}

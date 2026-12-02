using System;

namespace Accord;

internal static class RaiseAcceptPolicy
{
    internal static bool Allowed(bool automatic, bool enabled, bool dead, bool pendingRaise,
        bool raisePrompt, bool ready, bool buttonEnabled) =>
        automatic && enabled && dead && pendingRaise && raisePrompt && ready && buttonEnabled;
}

// Templates are evaluated from the client's Addon sheet, not English substrings.
internal sealed class RaisePromptMatcher(string generic, string named)
{
    internal const string NameMarker = "AccordRaiseRecipientMarker";
    private readonly string generic = Normalize(generic);
    private readonly string named = Normalize(named);

    internal bool Matches(string prompt)
    {
        prompt = Normalize(prompt);
        if (prompt.Length == 0) return false;
        if (generic.Length > 0 && prompt == generic) return true;
        int marker = named.IndexOf(NameMarker, StringComparison.Ordinal);
        if (marker < 0 || named.IndexOf(NameMarker, marker + NameMarker.Length, StringComparison.Ordinal) >= 0) return false;
        string prefix = named[..marker], suffix = named[(marker + NameMarker.Length)..];
        return prompt.Length > prefix.Length + suffix.Length &&
            prompt.StartsWith(prefix, StringComparison.Ordinal) && prompt.EndsWith(suffix, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(prompt.Substring(prefix.Length, prompt.Length - prefix.Length - suffix.Length));
    }

    private static string Normalize(string value) => string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

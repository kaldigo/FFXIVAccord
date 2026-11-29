namespace Accord;

internal static class RaiseAcceptPolicy
{
    internal static bool Allowed(bool automatic, bool enabled, bool dead, bool pendingRaise,
        bool ownedPrompt, bool ready, bool buttonEnabled) =>
        automatic && enabled && dead && pendingRaise && ownedPrompt && ready && buttonEnabled;
}

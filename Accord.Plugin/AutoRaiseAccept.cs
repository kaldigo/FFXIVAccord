using System;
using System.Collections.Generic;
using System.Linq;
using ECommons;
using ECommons.DalamudServices;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Accord;

internal sealed class AutoRaiseAccept
{
    private long nextCheck, nextReport;
    private string lastReason = "";
    private RaisePromptMatcher? matcher;

    internal unsafe void Tick(bool automatic, bool enabled)
    {
        // No UI scanning, sheet evaluation or IPC on the normal alive path.
        var player = Svc.Objects.LocalPlayer;
        if (player is null || !player.IsDead)
        {
            lastReason = "";
            return;
        }
        long now = Environment.TickCount64;
        if (now < nextCheck) return;
        nextCheck = now + 500;
        bool pending = player.StatusList.Any(s => s.StatusId == 148);
        var dialogs = new List<object>();
        void Waiting(string reason)
        {
            if (reason == lastReason && now < nextReport) return;
            bool changed = reason != lastReason;
            lastReason = reason;
            nextReport = now + 5000;
            AccordDiagnostics.DiagnosticLog.Event("Automation.RaiseWaiting", () => new
                { Reason = reason, Automatic = automatic, Enabled = enabled, PendingRaise = pending, Dialogs = dialogs });
            if (pending && changed) Svc.Log.Information("Accord raise acceptance waiting: {Reason}", reason);
        }
        if (!enabled) { Waiting("Auto-accept raise is disabled"); return; }
        if (!automatic) { Waiting("Accord auto mode is not active"); return; }
        if (HotbarLayoutStore.Loading) { Waiting("Loading"); return; }
        if (!pending) { Waiting("No pending raise"); return; }

        try
        {
            // The native Revive callback is not a reliable owner identifier for
            // a player's resurrection dialog. Match the two localized game prompts.
            matcher ??= new RaisePromptMatcher(
                Svc.SeStringEvaluator.EvaluateFromAddon(112, []).ExtractText(),
                Svc.SeStringEvaluator.EvaluateFromAddon(3787, [new(RaisePromptMatcher.NameMarker)]).ExtractText());
            for (int i = 1; i <= 4; i++)
            {
                var address = Svc.GameGui.GetAddonByName("SelectYesno", i).Address;
                if (address == 0) continue;
                var addon = (AddonSelectYesno*)address;
                bool ready = GenericHelpers.IsAddonReady(&addon->AtkUnitBase) && addon->IsVisible;
                bool buttonEnabled = ready && addon->YesButton != null && addon->YesButton->IsEnabled;
                bool recognized = ready && addon->PromptText != null &&
                    matcher.Matches(GenericHelpers.ReadSeString(&addon->PromptText->NodeText).TextValue);
                dialogs.Add(new { Index = i, Id = addon->Id, Ready = ready, ButtonEnabled = buttonEnabled, RecognizedRaise = recognized });
                if (!RaiseAcceptPolicy.Allowed(automatic, enabled, player.IsDead, pending, recognized, ready, buttonEnabled)) continue;

                new AddonMaster.SelectYesno(address) { RespectDisabledButtons = true, RespectHoldButtons = true }.Yes();
                nextCheck = now + 1000;
                lastReason = "";
                Svc.Log.Information("Accord clicked Accept on an incoming raise in auto mode.");
                AccordDiagnostics.DiagnosticLog.Event("Automation.RaiseAcceptRequested", () => new { Automatic = automatic, Dialogs = dialogs });
                return;
            }
            Waiting(dialogs.Count == 0 ? "Pending raise has no confirmation yet" : "No ready, enabled resurrection confirmation matched");
        }
        catch (Exception ex)
        {
            Waiting("Raise prompt check failed: " + ex.Message);
        }
    }
}

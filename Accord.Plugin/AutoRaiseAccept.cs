using System;
using System.Linq;
using ECommons;
using ECommons.DalamudServices;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace Accord;

internal sealed class AutoRaiseAccept
{
    private long nextCheck;

    internal unsafe void Tick(bool automatic, bool enabled)
    {
        // No UI scanning or IPC on the normal alive path.
        var player = Svc.Objects.LocalPlayer;
        if (!automatic || !enabled || player is null || !player.IsDead || HotbarLayoutStore.Loading)
            return;
        long now = Environment.TickCount64;
        if (now < nextCheck) return;
        nextCheck = now + 500;
        if (!player.StatusList.Any(s => s.StatusId == 148)) return;

        var agent = AgentRevive.Instance();
        var module = RaptureAtkModule.Instance();
        if (agent == null || agent->Revive == null || module == null) return;
        // Match the native callback recipient rather than translated prompt text.
        // The return-to-start confirmation belongs to a different recipient.
        for (int i = 1; i <= 4; i++)
        {
            var address = Svc.GameGui.GetAddonByName("SelectYesno", i).Address;
            if (address == 0) continue;
            var addon = (AddonSelectYesno*)address;
            bool owned = false;
            foreach (var entry in module->AddonCallbackMapping)
                if (entry.Item1 == addon->Id)
                {
                    owned = (void*)entry.Item2.EventInterface == (void*)agent->Revive;
                    break;
                }
            if (!RaiseAcceptPolicy.Allowed(automatic, enabled, player.IsDead, true, owned,
                    GenericHelpers.IsAddonReady(&addon->AtkUnitBase) && addon->IsVisible,
                    addon->YesButton != null && addon->YesButton->IsEnabled)) continue;

            new AddonMaster.SelectYesno(address) { RespectDisabledButtons = true, RespectHoldButtons = true }.Yes();
            nextCheck = now + 1000;
            Svc.Log.Information("Accord accepted an incoming raise in auto mode.");
            AccordDiagnostics.DiagnosticLog.Event("Automation.RaiseAccepted", () => new { Automatic = automatic });
            return;
        }
    }
}

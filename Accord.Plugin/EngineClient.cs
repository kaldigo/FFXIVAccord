using System;
using System.Linq;
using System.IO;
using Dalamud.Plugin.Ipc;
using ECommons.DalamudServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WrathFork.Contract;

namespace Accord;

internal sealed class EngineClient : IDisposable
{
    private readonly ICallGateSubscriber<string, object> notifications = Svc.PluginInterface.GetIpcSubscriber<string, object>("WrathFork.Settings.Changed.v2");
    private readonly Action<string> onChanged;
    internal EngineClient(Action changed) { onChanged = _ => changed(); notifications.Subscribe(onChanged); }
    private string Journal => Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "engine-operation.pending.json");
    internal bool HasPending => File.Exists(Journal);
    internal JObject Discover() => Decode(AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Discover.v2",
        Svc.PluginInterface.GetIpcSubscriber<string>("WrathFork.Settings.Discover.v2").InvokeFunc));
    internal JObject Validate(JObject patch) => Decode(AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Validate.v2",
        () => Svc.PluginInterface.GetIpcSubscriber<string, string>("WrathFork.Settings.Validate.v2").InvokeFunc(patch.ToString(Formatting.None))));
    internal JObject Stamp()
    {
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.SettingsStamp);
        var api = Svc.PluginInterface.GetIpcSubscriber<string>("WrathFork.Settings.Stamp.v1");
        return api.HasFunction ? Decode(AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Stamp.v1", api.InvokeFunc)) : Read();
    }
    internal void SetOpenerHold(bool held)
    {
        if (AccordDiagnostics.IntegrationTrace.Call("WrathFork.Openers.Hold.v1",
            () => Svc.PluginInterface.GetIpcSubscriber<bool, bool>("WrathFork.Openers.Hold.v1").InvokeFunc(held), write: true, input: new { Held = held }) != held)
            throw new InvalidOperationException("Wrath did not acknowledge the opener setting.");
    }
    internal JObject Read()
    {
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.SettingsRead);
        if (!Svc.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "WrathCombo" && p.IsLoaded))
            throw new InvalidOperationException("Load the Accord-compatible Wrath Combo build. Behaviour and live hotbar updates are unavailable.");
        var result = Decode(AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Read.v2",
            Svc.PluginInterface.GetIpcSubscriber<string>("WrathFork.Settings.Read.v2").InvokeFunc));
        if (result.Value<string>("Identity") != "WrathFork" || result.Value<int>("ApiVersion") != 2 || result.Value<int>("SettingsSchemaVersion") != 2 ||
            result.Value<string>("EngineVersion") != "1.0.4.27" ||
            Enum.GetNames<Feature>().Except(result["Features"]!.Values<string>()).Any())
            throw new InvalidOperationException("The fork API/settings capabilities do not match this reviewed setup.");
        if (result["PresetIds"]?["DOL_ContextTools"]?.Value<int>() != 51013 ||
            result["PresetIds"]?["FSH_ContextTools"]?.Value<int>() != 51014)
            throw new InvalidOperationException("Update Wrath Combo through the plugin installer before applying the compact gathering layouts.");
        if (result["Settings"]?["ActionRoutes"] is not JObject || result.Value<uint?>("DirectActionOffset") != DirectAction.Offset)
            throw new InvalidOperationException("Update the compatible Wrath fork before using configurable intent layouts.");
        return result;
    }

    internal void Apply(JObject snapshot, JObject patch, AccordSettings desired)
    {
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.SettingsApply);
        if (HasPending) throw new InvalidOperationException("A previous settings operation needs recovery before another update.");
        var compact = Svc.PluginInterface.GetIpcSubscriber<string, string>("WrathFork.Settings.Commit.v1");
        if (!compact.HasFunction) Validate(patch);
        var current = (JObject)snapshot["Settings"]!;
        var projected = SettingsPatch.Apply(current, patch, snapshot["KnownPresets"]!.Values<int>().ToHashSet());
        if (snapshot.Value<string>("Revision") == SettingsTransaction.Hash(projected))
        {
            desired.EngineConfigurationId = snapshot.Value<string>("ConfigurationId")!;
            desired.LastEngineRevision = snapshot.Value<string>("Revision")!;
            AccordDiagnostics.PerformanceTimings.SaveConfig(desired);
            Plugin.Instance.Settings = desired;
            return;
        }
        var request = new JObject { ["Instance"] = snapshot["Instance"]!.DeepClone(),
            ["ConfigurationId"] = snapshot["ConfigurationId"]!.DeepClone(), ["OperationId"] = Guid.NewGuid().ToString(),
            ["ExpectedRevision"] = snapshot["Revision"]!.DeepClone(), ["ExpectedSequence"] = snapshot["OperationSequence"]!.DeepClone(), ["Patch"] = patch.DeepClone() };
        Directory.CreateDirectory(Svc.PluginInterface.GetPluginConfigDirectory());
        var journal = new JObject { ["Request"] = request, ["Desired"] = JObject.FromObject(desired) };
        var temporary = Journal + ".tmp";
        using (AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.JournalWrite))
        {
            File.WriteAllText(temporary, journal.ToString());
            File.Move(temporary, Journal, true);
        }
        string payload = request.ToString(Formatting.None);
        var result = Decode(compact.HasFunction
            ? AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Commit.v1", () => compact.InvokeFunc(payload), write: true)
            : AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Apply.v2",
                () => Svc.PluginInterface.GetIpcSubscriber<string, string>("WrathFork.Settings.Apply.v2").InvokeFunc(payload), write: true));
        Acknowledge(desired, result);
    }

    internal void RestoreSettings(JObject before, AccordSettings choices)
    {
        if (HasPending && !Recover()) throw new InvalidOperationException("Cannot restore settings while an operation is unresolved.");
        var current = Read();
        var patch = SettingsPatch.RecoveryPatch((JObject)before["Settings"]!, (JObject)current["Settings"]!);
        Apply(current, patch, choices);
    }

    internal bool Recover()
    {
        if (!HasPending) return false;
        Read(); // Identity/capability check before replaying an interrupted operation.
        var journal = JObject.Parse(File.ReadAllText(Journal));
        var result = Decode(AccordDiagnostics.IntegrationTrace.Call("WrathFork.Settings.Apply.v2",
            () => Svc.PluginInterface.GetIpcSubscriber<string, string>("WrathFork.Settings.Apply.v2")
                .InvokeFunc(journal["Request"]!.ToString(Formatting.None)), write: true, input: new { Recovery = true }));
        var desired = journal["Desired"]!.ToObject<AccordSettings>()!;
        Acknowledge(desired, result);
        return true;
    }

    private void Acknowledge(AccordSettings desired, JObject result)
    {
        // Recovery acknowledges the old engine transaction, not newer independent UI choices.
        var latest = Plugin.Instance.Settings;
        desired.AutoRotationEnabled = latest.AutoRotationEnabled;
        desired.PvpAutoRotationEnabled = latest.PvpAutoRotationEnabled;
        desired.AutoAcceptRaise = latest.AutoAcceptRaise;
        desired.EmergencyRotation = latest.EmergencyRotation;
        desired.ContinuousDiagnostics = latest.ContinuousDiagnostics;
        desired.AutomaticEngine = latest.AutomaticEngine;
        desired.FollowAutoDuty = latest.FollowAutoDuty;
        desired.WrathPreferences = (JObject)latest.WrathPreferences.DeepClone();
        desired.RsrPreferences = new(latest.RsrPreferences);
        desired.EngineConfigurationId = result.Value<string>("ConfigurationId")!;
        desired.LastEngineRevision = result["Receipt"]!.Value<string>("CommittedRevision")!;
        // Persist acknowledgement before removing the replay record. If saving fails, retry the same operation ID.
        AccordDiagnostics.PerformanceTimings.SaveConfig(desired);
        Plugin.Instance.Settings = desired;
        File.Delete(Journal);
        Plugin.Instance.MigrationPending = false;
        Plugin.Instance.RequiresMigration = false;
    }

    internal void ReviewRejectedOperation()
    {
        if (!HasPending) return;
        // Keep the exact old request for diagnosis; explicitly abandon it without asserting new engine state.
        File.Move(Journal, Journal + ".abandoned-" + Guid.NewGuid().ToString("N"));
    }
    public void Dispose() => notifications.Unsubscribe(onChanged);

    private static JObject Decode(string value)
    {
        var result = JObject.Parse(value);
        if (result.Value<bool>("Success") != true)
            throw new InvalidOperationException("Fork rejected the request: " + result.Value<string>("Error"));
        return result;
    }
}

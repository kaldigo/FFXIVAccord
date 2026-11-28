using System;
using Dalamud.Plugin.Ipc;
using ECommons.DalamudServices;
using Newtonsoft.Json.Linq;

namespace Accord;

internal sealed class ExternalAutomationControl(
    Func<AutomaticRunner> selected, Func<bool> enabled, Func<string, string> request) : IDisposable
{
    private readonly ExternalAutomationPolicy policy = new();
    private readonly ICallGateProvider<string, string> api = Svc.PluginInterface.GetIpcProvider<string, string>("Accord.ExternalAutomation.v1");

    internal void Register() => api.RegisterFunc(Handle);

    private string Handle(string json)
    {
        try
        {
            var message = JObject.Parse(json);
            string command = message.Value<string>("Command") ?? "status";
            if (command is not ("status" or "set" or "forget")) throw new ArgumentException("Choose status, set or forget.");
            string engineName = message.Value<string>("Engine") ?? "";
            var engine = engineName switch { "Wrath" => AutomaticRunner.Wrath, "Rsr" => AutomaticRunner.Rsr, _ => AutomaticRunner.Off };
            if (engine == AutomaticRunner.Off) throw new ArgumentException("Engine must be Wrath or Rsr.");
            string source = message.Value<string>("Source") ?? "";
            if (command != "status" && (string.IsNullOrWhiteSpace(source) || source.Length > 128))
                throw new ArgumentException("A source name of at most 128 characters is required.");
            if (command == "set" && message["Enabled"]?.Type != JTokenType.Boolean)
                throw new ArgumentException("Enabled must be a boolean.");
            if (!Svc.Framework.IsInFrameworkUpdateThread)
            {
                if (command == "status") throw new InvalidOperationException("Read status on the framework thread.");
                _ = Svc.Framework.RunOnTick(() => Handle(json));
                return new JObject { ["Success"] = true, ["Version"] = 1, ["Queued"] = true }.ToString();
            }
            var current = selected();
            bool changed = false;
            if (command == "forget") policy.Forget(engine, source);
            if (command == "set")
            {
                bool wanted = message.Value<bool>("Enabled");
                if (policy.Observe(engine, current, source, wanted))
                {
                    changed = enabled() != wanted;
                    try { if (changed) request(wanted ? "on" : "off"); }
                    catch { policy.Forget(engine, source); throw; }
                }
                AccordDiagnostics.DiagnosticLog.Event("Automation.ExternalRequest", () => new
                {
                    Source = source, Engine = engineName, SelectedEngine = current.ToString(), Requested = wanted,
                    Accepted = engine == current, Changed = changed, Enabled = enabled()
                }, engineName + ":" + source);
            }
            return new JObject { ["Success"] = true, ["Version"] = 1, ["SelectedEngine"] = current.ToString(),
                ["Accepted"] = current == engine, ["Enabled"] = enabled(), ["Changed"] = changed }.ToString();
        }
        catch (Exception ex)
        {
            return new JObject { ["Success"] = false, ["Version"] = 1, ["Error"] = ex.Message }.ToString();
        }
    }

    public void Dispose() => api.UnregisterFunc();
}

global using Dalamud.Bindings.ImGui;
using System;
using System.IO;
using System.Numerics;
using Dalamud.Interface.Utility;
using System.Linq;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Accord;

public sealed class Plugin : IDalamudPlugin
{
    internal static Plugin Instance = null!;
    private readonly Dalamud.Interface.Windowing.WindowSystem windows = new("Accord");
    private readonly AccordWindow window;
    internal bool MigrationPending;
    internal bool RequiresMigration;
    internal string MigrationSource = "";
    internal AccordSettings Settings;
    private readonly SetupController setup;
    private readonly BossModMovement bossModMovement;
    internal string BossModMovementStatus => bossModMovement.Status;
    internal readonly AutomationControl Automation;
    private readonly AutoRaiseAccept autoRaiseAccept = new();

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        Instance = this;
        ECommonsMain.Init(pluginInterface, this, Module.DalamudReflector);
        // Preserve the combined source and require a reviewed API import before replacing it.
        var file = pluginInterface.ConfigFile;
        if (file.Exists && JObject.Parse(File.ReadAllText(file.FullName))["EnabledActionsV6"] is not null)
        {
            string backup = Path.Combine(pluginInterface.GetPluginConfigDirectory(), "combined-prototype-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
            Directory.CreateDirectory(pluginInterface.GetPluginConfigDirectory());
            File.Copy(file.FullName, backup, false);
            var combined = JObject.Parse(File.ReadAllText(file.FullName));
            Settings = combined["Accord"]?.ToObject<AccordSettings>() ?? new AccordSettings();
            MigrationSource = backup;
            Settings.ActiveJobs = new SetupPack().SelectedJobs(Settings).Select(j => j.JobId).ToHashSet();
            Settings.PreparedJobs.Clear();
            Settings.SharedSettingsPrepared = false;
            Settings.EngineConfigurationId = "";
            Settings.LastEngineRevision = "";
            Settings.LiveMode = false;
            MigrationPending = true;
            RequiresMigration = true;
        }
        else Settings = pluginInterface.GetPluginConfig() as AccordSettings ?? new AccordSettings();
        if (Settings.Version < 2 && !MigrationPending)
        {
            Directory.CreateDirectory(pluginInterface.GetPluginConfigDirectory());
            if (file.Exists)
                File.Copy(file.FullName, Path.Combine(pluginInterface.GetPluginConfigDirectory(),
                    "before-shared-preferences-" + Guid.NewGuid().ToString("N") + ".json"), false);
            Settings.SharedPvP();
            Settings.PvP.PendingLayouts.IntersectWith(Settings.PvP.ActiveJobs);
            Settings.Version = 2;
            pluginInterface.SavePluginConfig(Settings);
        }
        if (Settings.MigrateRoleMechanics()) pluginInterface.SavePluginConfig(Settings);
        setup = new SetupController();
        bossModMovement = new BossModMovement();
        Automation = new AutomationControl();
        window = new AccordWindow(setup);
        windows.AddWindow(window);
        if (MigrationPending) Open();
        DiagnosticCapturePanel.Init();
        Svc.Commands.AddHandler("/accord", new Dalamud.Game.Command.CommandInfo((_, args) => setup.Run(() => AccordUi.Command(args))) { HelpMessage = "Open Accord setup and hotbar controls." });
        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenConfigUi += Open;
        pluginInterface.UiBuilder.OpenMainUi += Open;
        Svc.Framework.Update += Update;
    }

    internal void Open() { window.IsOpen = true; window.BringToFront(); }
    private void Update(IFramework _)
    {
        AccordDiagnostics.IntegrationTrace.Frame(() => new { Job = PlayerJob(), Territory = Svc.ClientState.TerritoryType,
            Combat = Svc.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat],
            Loading = HotbarLayoutStore.Loading, Target = Svc.Targets.Target?.GameObjectId,
            Automatic = Settings.AutoRotationEnabled, Movement = bossModMovement.Status });
        AccordDiagnostics.PerformanceTimings.Report();
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.Framework);
        DiagnosticCapturePanel.Tick();
        Automation.Tick();
        autoRaiseAccept.Tick(Automation.CanAcceptRaise, Settings.AutoAcceptRaise);
        setup.Run(setup.Tick);
        bossModMovement.Tick(setup, Automation.UsesRsrPositionals);
    }
    private static uint PlayerJob() => ECommons.GameHelpers.Player.Available ? (uint)ECommons.GameHelpers.Player.Job : 0;
    private void Draw()
    {
        if (!window.IsOpen) return;
        windows.Draw();
    }
    internal void DrawMigration()
    {
        ImGui.TextUnformatted("Import personal settings");
        ImGui.TextWrapped(setup.MigrationSummary);
        ImGui.TextWrapped(setup.Status);
        if (ImGui.Button("Preview personal settings import")) setup.Run(setup.PreviewMigration);
        if (setup.MigrationReady && ImGui.Button("Import these personal settings")) setup.Run(setup.ImportMigration);
        if (!RequiresMigration && !setup.HasPendingOperation && ImGui.Button("Cancel import")) MigrationPending = false;
        if (setup.HasPendingOperation && ImGui.Button("Keep recovery record and review again")) setup.Run(setup.AbandonPendingOperation);
    }
    public void Dispose()
    {
        Svc.Framework.Update -= Update;
        DiagnosticCapturePanel.Dispose();
        Automation.Dispose();
        Svc.PluginInterface.UiBuilder.Draw -= Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= Open;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= Open;
        Svc.Commands.RemoveHandler("/accord");
        bossModMovement.Dispose();
        setup.Dispose();
        windows.RemoveAllWindows();
        ClassIcons.Dispose();
        HotbarLayoutStore.Reset();
        ECommonsMain.Dispose();
    }
}

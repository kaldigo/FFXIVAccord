using System;
using System.Numerics;
using Dalamud.Interface.Windowing;
using ECommons.GameHelpers;
using AetherglassUI;
using System.Linq;
using System.Collections.Generic;
using Page = Accord.AccordUi.Page;

namespace Accord;

internal sealed class AccordWindow : Window
{
    private readonly AccordShell shell = new();
    private readonly SetupController setup;
    internal AccordWindow(SetupController setup) : base("Accord###Accord", AetherglassUI.WindowShell.HostFlags)
    {
        this.setup = setup;
        Size = new Vector2(980, 680);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new(360, 320), MaximumSize = new(5000, 5000) };
    }
    private readonly WindowShell importShell=new();
    public override void PreDraw() => AetherglassUI.WindowShell.PushHostStyle();
    public override void PostDraw() => AetherglassUI.WindowShell.PopHostStyle();
    public override void Draw()
    {
        if (Plugin.Instance.MigrationPending){
            importShell.Close=()=>IsOpen=false;
            importShell.Draw("Accord","Import",[new AetherglassUI.Destination("import","Personal settings import","I",Plugin.Instance.DrawMigration)],DrawHeaderMark);
            return;
        }
        LayoutEditor.BeginSession(setup);
        string job = Player.Available ? Player.Job.ToString() : "Offline";
        shell.Draw(job, Plugin.Instance.Automation.HeaderEngine, DrawTask, () =>
        {
            if (!string.IsNullOrWhiteSpace(setup.Status))
            {
                ImGui.TextDisabled(setup.Status.Split('\n')[0]);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(setup.Status);
            }
        }, Plugin.Instance.Automation.DrawDock, () => IsOpen = false, Topics, DrawHeaderMark,
            LayoutEditor.PendingChanges(setup,()=>shell.OpenTask(TaskPage.Preview)));
    }
    private static void DrawHeaderMark(Vector2 headerPosition, float size)
    {
        var texture = ECommons.DalamudServices.Svc.Texture
            .GetFromManifestResource(typeof(AccordWindow).Assembly, "Accord.mark.png")
            .GetWrapOrDefault();
        if (texture == null) return;

        ImGui.GetWindowDrawList().AddImage(texture.Handle, headerPosition, headerPosition + new Vector2(size));
    }

    private void Layout(Page page) => LayoutEditor.Draw(setup, page);
    private Topic Permissions(bool global)
    {
        var job=Player.Available?setup.Pack.Find((uint)Player.Job):null;
        var pvp=job!=null && SetupController.IsPvP?setup.PvP.Pack.Find(job.JobId):null;
        return new(global?"Global permissions":"Effective permissions",VariantDefinitions.All.Select(d=>{
            string detail=global?(job==null?d.Description:pvp==null?JobIntents.Describe(job.JobId,d.Id):pvp.Descriptions.GetValueOrDefault(d.Id,d.Description)):
                setup.Settings.AutomationTarget(d.Id,job?.JobId??0,SetupController.IsPvP);
            return AccordControls.Flag(d.Id.ToString(),d.Label,()=>global?setup.Settings.Enabled(d.Id):setup.VariantEnabled(d.Id),
                v=>setup.Run(()=>setup.SetVariant(d.Id,v,global:global)),detail);
        }).ToArray());
    }
    private static Topic Editor(string title,string label,Action draw,string keywords="")=>
        new(title,new Setting("editor",label,()=>{},keywords){ExpandedContent=draw});
    private Topic BossModMovementRows() => new("BossMod Reborn movement",
        AccordControls.Flag("role-distances", "Use target distances by role",
            () => setup.Settings.BossModMovement.UseRoleDistances,
            value => setup.Run(() => setup.SetBossModMovement(setup.Settings.BossModMovement with { UseRoleDistances = value })),
            "Saves the current PvE role in BossMod Reborn on job or setting changes. Turning this off keeps the saved distances."),
        new Setting("target-distances", "Target distances by role (yalms)", () => {}, "melee tank ranged healer minimum maximum")
        {
            Visible = () => setup.Settings.BossModMovement.UseRoleDistances,
            ExpandedContent = DrawBossModDistances,
        },
        AccordControls.Flag("wrath-positionals", "Follow Wrath's rear and flank hints",
            () => setup.Settings.BossModMovement.FollowWrathPositionals,
            value => setup.Run(() => setup.SetBossModMovement(setup.Settings.BossModMovement with { FollowWrathPositionals = value })),
            "Uses Goes to specified positional in the active BossMod Reborn movement preset."),
        new Setting("bossmod-status", "Movement status", () => ImGui.TextWrapped(Plugin.Instance.BossModMovementStatus))
        {
            Visible = () => Plugin.Instance.BossModMovementStatus.Length > 0,
        });

    private void DrawBossModDistances()
    {
        var saved = setup.Settings.BossModMovement;
        var movement = saved;
        const float gap = BossModMovementSettings.MinimumBand;
        const float lowerMax = BossModMovementSettings.MinimumMaximum;
        foreach (var role in new[] { JobRole.Melee, JobRole.Tank })
        {
            var (min, max) = saved.Distances(role)!.Value;
            bool changed = ImGui.SliderFloat($"{role} min", ref min, BossModMovementSettings.HitboxGap, max - gap, "%.1f");
            changed |= ImGui.SliderFloat($"{role} max", ref max, Math.Max(lowerMax, min + gap), 3, "%.1f");
            if (changed)
                movement = role == JobRole.Melee
                    ? movement with { MeleeMinimum = min, MeleeMaximum = max }
                    : movement with { TankMinimum = min, TankMaximum = max };
        }
        float ranged = saved.Distances(JobRole.PhysicalRanged)!.Value.Maximum;
        float healer = saved.Distances(JobRole.Healer)!.Value.Maximum;
        if (ImGui.SliderFloat("Ranged DPS max", ref ranged, lowerMax, 25, "%.1f"))
            movement = movement with { RangedMaximum = ranged };
        if (ImGui.SliderFloat("Healer max", ref healer, lowerMax, 25, "%.1f"))
            movement = movement with { HealerMaximum = healer };
        if (movement != saved)
            setup.Run(() => setup.SetBossModMovement(movement));
        ImGui.TextWrapped("Enable Follow target in BossMod. Distances are measured between hitboxes. Ranged DPS and healers keep a 0.5y gap. Movement presets can override these preferences.");
    }

    private Topic[]? Topics(TaskPage task)=>task switch {
        TaskPage.Home=>[Plugin.Instance.Automation.PlaySettings(),Permissions(false)],
        TaskPage.Permissions=>[Permissions(true),LayoutEditor.RotationRows(LayoutEditor.RotationSection.Tanking)],
        TaskPage.Enemies=>[..WrathSettingsPanel.Rows(task),LayoutEditor.RotationRows(LayoutEditor.RotationSection.Targeting)],
        TaskPage.Integrations=>[BossModMovementRows()],
        TaskPage.Healing=>[LayoutEditor.RotationRows(LayoutEditor.RotationSection.Healing),..WrathSettingsPanel.Rows(task)],
        TaskPage.Opener=>[LayoutEditor.RotationRows(LayoutEditor.RotationSection.Openers)],
        TaskPage.JobTuning=>WrathSettingsPanel.Rows(task),
        TaskPage.Managed=>AccordUi.Managed(setup),
        TaskPage.Trace=>RotationTestingPanel.Rows(),
        TaskPage.Recovery=>AccordUi.Recovery(setup),
        TaskPage.DutyLog=>DiagnosticCapturePanel.Rows(),
        TaskPage.Rsr=>RsrSettingsPanel.Rows(),
        TaskPage.Reserved=>[Editor("Wrath · layout draft","Rotation button exclusions",()=>Layout(Page.Exclusions)),
            Editor("RSR · current job and combat mode","Manual action permissions",RsrPermissionsPanel.Draw)],
        TaskPage.PvP=>[Editor("Layout draft","PvP hotbar setup",()=>Layout(Page.PvPGlobal)),..WrathSettingsPanel.Rows(task)],
        _=>null
    };
    private void DrawTask(TaskPage task)
    {
        switch(task){
            case TaskPage.Jobs: AccordUi.DrawClassSelection(setup); break;
            case TaskPage.Mapping: LayoutEditor.DrawStudio(setup,shell.ConsumeReveal(TaskPage.Mapping)!=null); break;
            case TaskPage.RoleActions: Layout(Page.RoleActions); break;
            case TaskPage.Groups: Layout(Page.Groups); break;
            case TaskPage.Overrides: Layout(Page.Overrides); break;
            case TaskPage.PvPOverrides: Layout(Page.PvPOverrides); break;
            case TaskPage.Preview:
                Layout(Page.Preview);
                if(AetherglassUI.Controls.ActionButton("Open hotbar update and apply controls"))shell.OpenTask(TaskPage.Managed);
                break;
        }
    }
}

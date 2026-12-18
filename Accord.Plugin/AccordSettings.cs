using System;
using System.Collections.Generic;
using System.Linq;

namespace Accord;

public enum AutomationEngine { Wrath, Rsr }

public enum VariantId { Burst, Protection, Support, ClassMechanics, RoleMechanics }

public sealed class AccordSettings : Dalamud.Configuration.IPluginConfiguration
{
    public bool OpenerHoldMigrated { get; set; }
    public bool HoldWrathOpeners { get; set; }

    internal WrathFork.Contract.RotationPreferences EffectiveRotation(uint job)
    {
        var rotation = Layouts.Resolve(job).Rotation;
        if (HoldWrathOpeners) rotation.Openers = false;
        return rotation;
    }

    public bool RoleMechanicsMigrated { get; set; }
    internal bool MigrateRoleMechanics()
    {
        if (RoleMechanicsMigrated) return false;
        if (!Variants.ContainsKey(VariantId.RoleMechanics))
            Variants[VariantId.RoleMechanics] = WrathPreferences.Value<bool?>("AutoRoleMechanics") ?? false;
        RoleMechanicsMigrated = true;
        return true;
    }
    internal bool EffectiveRoleMechanics(uint job) => Enabled(VariantId.RoleMechanics, job);

    public bool EmergencyRotation { get; set; }
    public bool ContinuousDiagnostics { get; set; }
    public bool PvpAutoRotationEnabled { get; set; }
    public bool AutoRotationEnabled { get; set; }
    public bool AutoAcceptRaise { get; set; } = true;
    public bool FollowAutoDuty { get; set; }
    public Newtonsoft.Json.Linq.JObject WrathPreferences { get; set; } = global::Accord.WrathPreferences.Resolve(new());
    public AutomationEngine? AutomaticEngine { get; set; }
    public Dictionary<string, bool> RsrPreferences { get; set; } = new();
    public LayoutPreferences Layouts { get; set; } = new();
    public PvPSettings PvP { get; set; } = new();
    public int Version { get; set; } = 1;
    public string EngineConfigurationId { get; set; } = "";
    public string LastEngineRevision { get; set; } = "";
    public Dictionary<VariantId, bool> Variants { get; set; } = new();
    // No classes are managed until explicitly selected, including upgrades.
    public HashSet<uint>? ActiveJobs { get; set; } = new();
    public Dictionary<uint, int> PreparedJobs { get; set; } = new();
    public bool SharedSettingsPrepared { get; set; }
    public bool LiveMode { get; set; }
    public bool ClearOtherActions { get; set; }
    public bool ManualLogoutFallback { get; set; } = true;
    public BossModMovementSettings BossModMovement { get; set; } = new();
    public string LastHotbarBackup { get; set; } = "";
    public bool Enabled(VariantId id) => Variants.GetValueOrDefault(id);
    public bool Enabled(VariantId id, uint job) => Layouts.Classes.TryGetValue(job, out var over) && over.Automation.TryGetValue(id, out var value)
        ? value : Layouts.Roles.TryGetValue(LayoutPreferences.Role(job), out var role) && role.Automation.TryGetValue(id, out var byRole) ? byRole : Enabled(id);
    public bool Enabled(VariantId id, uint job, bool pvp) => pvp ? Layouts.PvP.Enabled(id, job, Enabled(id, job)) : Enabled(id, job);
    public string AutomationTarget(VariantId id, uint job, bool pvp)
    {
        if (ActiveJobs?.Contains(job) != true) return "Global";
        if (pvp && Layouts.PvP.AutomationTarget(id, job) is { } target) return target.Name;
        return Layouts.Classes.TryGetValue(job, out var over) && over.Automation.ContainsKey(id) ? "class override" : Layouts.Roles.TryGetValue(LayoutPreferences.Role(job), out var role) && role.Automation.ContainsKey(id) ? "role override" : "Global";
    }
    public void SetAutomation(VariantId id, bool value, uint currentJob = 0, bool pvp = false)
    {
        if (ActiveJobs?.Contains(currentJob) == true && pvp && Layouts.PvP.AutomationTarget(id, currentJob) is { } target)
            target.Value.Automation[id] = value;
        else if (ActiveJobs?.Contains(currentJob) == true && Layouts.Classes.TryGetValue(currentJob, out var over) && over.Automation.ContainsKey(id))
            over.Automation[id] = value;
        else if (ActiveJobs?.Contains(currentJob) == true && Layouts.Roles.TryGetValue(LayoutPreferences.Role(currentJob), out var role) && role.Automation.ContainsKey(id))
            role.Automation[id] = value;
        else Variants[id] = value;
    }

    // Runtime normal choices are refreshed; explicit PvP overlays remain separate.
    public PvPSettings SharedPvP()
    {
        PvP.ActiveJobs = new HashSet<uint>(ActiveJobs ?? []);
        PvP.Variants = new Dictionary<VariantId, bool>(Variants);
        PvP.Overrides = Layouts.PvP;
        PvP.Layouts = Layouts;
        PvP.ClassAutomation = new();
        foreach (var job in ActiveJobs ?? [])
            PvP.ClassAutomation[job] = System.Enum.GetValues<VariantId>().ToDictionary(id => id, id => Enabled(id, job));
        PvP.LiveMode = LiveMode;
        PvP.ClearOtherActions = ClearOtherActions;
        PvP.PendingLayouts.IntersectWith(PvP.ActiveJobs);
        return PvP;
    }
}

public sealed record BossModMovementSettings(
    bool UseRoleDistances = false,
    bool FollowWrathPositionals = false,
    float MeleeMaximum = 2.5f,
    float RangedMinimum = 0.5f, // Retain the legacy setting for configuration compatibility.
    float RangedMaximum = 15f)
{
    // Property initializers also apply when older JSON lacks these fields.
    public float MeleeMinimum { get; init; } = 0.5f;
    public float TankMinimum { get; init; } = 0.5f;
    public float TankMaximum { get; init; } = 2f;
    public float HealerMaximum { get; init; } = 12f;

    internal const float HitboxGap = 0.5f;
    internal const float MinimumBand = 0.1f;
    internal const float MinimumMaximum = 1.1f;

    internal (float Minimum, float Maximum)? Distances(JobRole role)
    {
        if (!UseRoleDistances) return null;
        if (role is JobRole.Melee or JobRole.Tank)
        {
            bool tank = role == JobRole.Tank;
            float max = Normalize(tank ? TankMaximum : MeleeMaximum, MinimumMaximum, 3, tank ? 2 : 2.5f);
            return (Normalize(tank ? TankMinimum : MeleeMinimum, HitboxGap, max - MinimumBand, HitboxGap), max);
        }
        // Ignore the legacy four-yalm ranged minimum. Keep only the shared hitbox gap.
        return role switch
        {
            JobRole.Healer => (HitboxGap, Normalize(HealerMaximum, MinimumMaximum, 25, 12)),
            JobRole.PhysicalRanged or JobRole.MagicalRanged => (HitboxGap, Normalize(RangedMaximum, MinimumMaximum, 25, 15)),
            _ => null,
        };
    }

    private static float Normalize(float value, float lower, float upper, float fallback)
        => MathF.Round(Math.Clamp(float.IsFinite(value) ? value : fallback, lower, upper), 1);
}

internal sealed record VariantDefinition(VariantId Id, string Label, string Icon, string Description);

internal static class VariantDefinitions
{
    internal static readonly VariantDefinition[] All =
    [
        new(VariantId.Burst, "Auto burst", "SwordUnsheathed", "Delegate burst initiation; ST/AoE carries out the accepted sequence. Also enables supported activity damage buffs. Direct activity attacks remain included regardless of automation toggles."),
        new(VariantId.Protection, "Auto protection", "Tank", "Use reviewed protection through rotation presses, including supported activity mitigation and enemy control. With Wrath auto-rotation enabled, also enables preventive healer shields and mitigation responses to raidwides/tankbusters."),
        new(VariantId.Support, "Auto support", "Healer", "Use reviewed support, including supported activity healing, resurrection and recovery potions. With Wrath auto-rotation enabled, also enables raises, Esuna, Kardia management, pre-emptive healing and raidwide healing responses."),
        new(VariantId.RoleMechanics, "Auto role mechanics", "PartyLeader", "Automatically pull selected packs and pick up loose adds as a tank, respecting party and alliance tank ownership."),
        new(VariantId.ClassMechanics, "Auto class mechanics", "GoldStar", "Delegate job mechanics such as dances, cards and songs, plus supported activity utility. Effects depend on the job and activity."),
    ];
}

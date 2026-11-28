using Accord;

internal static class ExternalAutomationTests
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool ok, string reason) { checks++; if (!ok) throw new Exception(reason); }
        var policy = new ExternalAutomationPolicy();
        Check(!policy.Observe(AutomaticRunner.Rsr, AutomaticRunner.Wrath, "RSR IPC", true), "Inactive engine enabled automation");
        Check(!policy.Observe(AutomaticRunner.Rsr, AutomaticRunner.Wrath, "RSR IPC", false), "Unused peer stop disabled automation");
        Check(policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Wrath, "BOCCHI", true), "Selected engine request lost");
        Check(!policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Wrath, "BOCCHI", true), "Repeated external enable undid a manual toggle");
        Check(policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Wrath, "BOCCHI", false), "Selected source could not stop");
        Check(policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Wrath, "BOCCHI", true), "New rising edge could not start");
        Check(policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Wrath, "AutoDuty", true), "Independent source was deduplicated");
        policy.Forget(AutomaticRunner.Wrath, "BOCCHI");
        Check(policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Wrath, "BOCCHI", true), "Released source could not request again");
        Check(policy.Observe(AutomaticRunner.Rsr, AutomaticRunner.Rsr, "RSR IPC", true), "User-selected engine could not start");
        Check(!policy.Observe(AutomaticRunner.Wrath, AutomaticRunner.Rsr, "AutoDuty", true), "Request changed user engine selection");
        Check(!policy.Observe(AutomaticRunner.Off, AutomaticRunner.Off, "AutoDuty", true), "No-engine state accepted automation");
        return checks;
    }
}

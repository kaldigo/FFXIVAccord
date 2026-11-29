using Accord;

internal static class RaiseAcceptTests
{
    internal static int Run()
    {
        for (int mask = 0; mask < 128; mask++)
        {
            bool Bit(int n) => (mask & (1 << n)) != 0;
            bool result = RaiseAcceptPolicy.Allowed(Bit(0), Bit(1), Bit(2), Bit(3), Bit(4), Bit(5), Bit(6));
            if (result != (mask == 127)) throw new Exception("Raise accepted without all eligibility and prompt guards.");
        }
        var upgraded = Newtonsoft.Json.JsonConvert.DeserializeObject<AccordSettings>("{\"AutoRotationEnabled\":true}")!;
        if (!upgraded.AutoAcceptRaise) throw new Exception("Upgrade did not enable auto-mode raise acceptance.");
        upgraded.AutoAcceptRaise = false;
        var restored = Newtonsoft.Json.JsonConvert.DeserializeObject<AccordSettings>(Newtonsoft.Json.JsonConvert.SerializeObject(upgraded))!;
        if (restored.AutoAcceptRaise) throw new Exception("Raise acceptance opt-out was not preserved.");
        return 130;
    }
}

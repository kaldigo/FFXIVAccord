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
        int count = 130;
        void Check(bool value, string message) { count++; if (!value) throw new Exception(message); }
        foreach (var (generic, named, offer) in new[] {
            ("Accept Raise?", "Accept Raise from " + RaisePromptMatcher.NameMarker + "?", "Accept Raise from Test Healer?"),
            ("Willst du dich wiederbeleben lassen? ", "Willst du dich von " + RaisePromptMatcher.NameMarker + " wiederbeleben lassen?", "Willst du dich von Test Healer wiederbeleben lassen?"),
            ("Accepter la résurrection\u00a0?", "Accepter la résurrection de " + RaisePromptMatcher.NameMarker + "\u00a0?", "Accepter la résurrection de Test Healer\u00a0?"),
            ("蘇生を受けますか？", RaisePromptMatcher.NameMarker + "からの蘇生を受けますか？", "テストからの蘇生を受けますか？") })
        {
            var matcher = new RaisePromptMatcher(generic, named);
            Check(matcher.Matches(generic), "Generic raise prompt was missed");
            Check(matcher.Matches(offer), "Named raise prompt was missed");
            Check(matcher.Matches("\n " + offer.Replace(" ", "\n  ") + " \n"), "Raise prompt whitespace changed its meaning");
            Check(!matcher.Matches(""), "Empty prompt was accepted");
            Check(!matcher.Matches("Return to the starting point for The Dungeon?"), "Return prompt was accepted");
            Check(!matcher.Matches("Join Test Healer's party?"), "Party invite was accepted");
            Check(!matcher.Matches("Accept Teleport from Test Healer?"), "Teleport was accepted");
            Check(!matcher.Matches("Use a Phoenix Down?"), "Item confirmation was accepted");
            Check(!matcher.Matches(named.Replace(RaisePromptMatcher.NameMarker, "")), "Empty raise sender was accepted");
            Check(!matcher.Matches(offer + " Unrelated text"), "Only a substring matched");
            // A different native callback owner no longer prevents a recognized offer.
            Check(RaiseAcceptPolicy.Allowed(true,true,true,true,matcher.Matches(offer),true,true), "Recognized pending raise was blocked");
            Check(!RaiseAcceptPolicy.Allowed(true,true,true,false,matcher.Matches(offer),true,true), "Raise text without a pending raise was accepted");
            Check(!RaiseAcceptPolicy.Allowed(true,true,true,true,matcher.Matches(offer),true,false), "Disabled Accept button was accepted");
        }
        Check(!new RaisePromptMatcher("", "").Matches("Accept Raise?"), "Missing game templates did not fail closed");
        Check(!new RaisePromptMatcher("", "Unknown " + RaisePromptMatcher.NameMarker + RaisePromptMatcher.NameMarker).Matches("Unknown Healer"), "Malformed template was accepted");
        return count;
    }
}

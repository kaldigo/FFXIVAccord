using System;
using System.Collections.Generic;
using System.Globalization;

namespace Accord;

// BossMod exposes the structured thresholds through Configuration, but its
// scalar SetTransient converter cannot write them. /bmrai saves the active role.
internal sealed class BossModRoleDistances
{
    private (uint Job, JobRole Role, float Min, float Max)? pending;
    private long due;
    private bool? legacy;
    private string status = "";

    internal void Reset()
    {
        pending = null;
        legacy = null;
        status = "";
    }

    internal bool Legacy => legacy == true;

    internal string Update(long now, uint job, JobRole role, float min, float max,
        Func<List<string>> read, Func<string, bool> execute)
    {
        var request = (job, role, min, max);
        if (pending != request)
        {
            pending = request;
            // Wait for BossMod's world state to see the new role and coalesce slider edits.
            due = now + 900;
            status = "";
        }
        if (now < due || Legacy) return status;
        due = now + 5000;
        var values = read();
        if (values.Count > 0 && values[0].StartsWith("Field not found DistanceThresholds", StringComparison.Ordinal))
        {
            legacy = true;
            return status = "";
        }
        if (!TryRead(values, role, out var current))
            return status = "Cannot read BossMod Reborn role distances.";
        legacy = false;
        // Commands persist and can echo to chat. Never loop on an unconfirmed
        // command. A new job, setting change or re-enable allows another attempt.
        due = long.MaxValue;
        status = "BossMod Reborn did not confirm the distance. Change the setting or re-enable to retry.";
        var desired = (min, max);
        // Each command clamps against the other bound. Expand before shrinking.
        for (int i = 0; i < 2 && current != desired; i++)
        {
            bool setMin = current.Min != min && min <= current.Max;
            string command = setMin ? "mindistance" : "maxdistancetarget";
            float value = setMin ? min : max;
            if (!execute("/bmrai " + command + " " + value.ToString("0.0", CultureInfo.InvariantCulture)) ||
                !TryRead(read(), role, out current) || (setMin ? current.Min : current.Max) != value)
                return status;
        }
        if (current != desired) return status = "BossMod Reborn role distances do not match.";
        return status = "";
    }

    // Configuration returns the record's ToString(), using the game's culture.
    internal static bool TryRead(List<string> rows, JobRole role, out (float Min, float Max) distance)
    {
        distance = default;
        string key = role switch
        {
            JobRole.Tank => "Tank",
            JobRole.Healer => "Healer",
            JobRole.Melee => "Melee",
            JobRole.PhysicalRanged or JobRole.MagicalRanged => "Ranged",
            _ => "",
        };
        if (key.Length == 0 || rows.Count != 1) return false;
        var text = rows[0];
        string marker = key + " = TargetDistanceRange { Minimum = ";
        int start = text.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return false;
        start += marker.Length;
        const string separator = ", Maximum = ";
        int mid = text.IndexOf(separator, start, StringComparison.Ordinal);
        if (mid < 0) return false;
        int end = text.IndexOf('}', mid);
        return end > mid + separator.Length &&
            Number(text[start..mid], out distance.Min) &&
            Number(text[(mid + separator.Length)..end], out distance.Max) &&
            distance.Min <= distance.Max;

        static bool Number(string token, out float value) =>
            float.TryParse(token.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && value is >= 0 and <= 30;
    }
}

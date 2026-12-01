using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

[Flags]
internal enum CompatibilityEvidence
{
    Detected = 1,
    ChangeVerified = 2,
    RestorationVerified = 4
}

internal static class CompatibilityReport
{
    public const string EngineRevision = "scope.2";

    // Deliberately accepts no registry values, personal details, timestamps or machine identifiers.
    public static string Serialize(int windowsBuild, IEnumerable<KeyValuePair<string, CompatibilityEvidence>> evidence)
    {
        return new JavaScriptSerializer().Serialize(new
        {
            schema_version = "0.1",
            engine_revision = EngineRevision,
            windows_build = windowsBuild > 0 ? (int?)windowsBuild : null,
            verification_scope = "preference_readback",
            rules = evidence.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => new
            {
                rule_id = item.Key,
                detected = (item.Value & CompatibilityEvidence.Detected) != 0,
                change_verified = (item.Value & CompatibilityEvidence.ChangeVerified) != 0,
                restoration_verified = (item.Value & CompatibilityEvidence.RestorationVerified) != 0
            }).ToArray()
        });
    }
}

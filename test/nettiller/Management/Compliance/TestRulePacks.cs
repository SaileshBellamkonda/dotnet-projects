// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Builds the JSON of small rule packs, so that a test shows only the part it is about, and loads it the way a host does.
/// </summary>
internal static class TestRulePacks
{
	public static string Rule(string id, string check, string appliesTo = "{}") =>
		$$"""{ "id": "{{id}}", "title": "Rule {{id}}", "severity": "high", "appliesTo": {{appliesTo}}, "check": {{check}} }""";

	public static string Pack(params string[] rules) =>
		$$"""{ "id": "branch", "version": "1.0", "rules": [{{string.Join(", ", rules)}}] }""";

	public static ComplianceRulePack Load(string json)
	{
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));
		return ComplianceRulePackLoader.Load(stream);
	}
}

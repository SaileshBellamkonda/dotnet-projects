// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// The rule pack that the package ships, as the JSON that the loader of the compliance package reads. It is part of the source, so that nothing has to be found in the assembly at run time.
/// The rules of each platform are in a part of their own.
/// </summary>
internal static partial class BaselinePack
{
	// The SNMP versions that send a community in clear. It stands above the pack, whose building reads it: static fields are set in the order they are written.
	private static readonly string[] _communityVersions = ["1", "2c"];

	/// <summary>Gets the rule pack.</summary>
	internal static string Json { get; } = Build();

	// Where a rule names the lines of the version 1 and 2c receivers, which Cisco and EOS write alike.
	private const string RECEIVERS = "@receivers@";

	// Each part adds the rules of its platform, as objects with commas between them.
	static partial void AddCiscoIos(List<string> rules);

	static partial void AddAristaEos(List<string> rules);

	static partial void AddVyos(List<string> rules);

	// One literal for each version and each way of writing the options before it: a literal matches from the start of a line, so it has to name them in the order
	// of the line. The community follows the version, and is masked there.
	private static string ReceiverLines() =>
		string.Join(
			",\n",
			ReceiverOptions(vrf: true, kind: true, port: true)
				.SelectMany(static options => _communityVersions.Select(version => $$"""{ "literal": "snmp-server host <any> {{options}}version {{version}} <redacted>" }""")));

	// The options that may stand between the address of a receiver and its version, each once and in any order. "traps" and "informs" are one option.
	private static IEnumerable<string> ReceiverOptions(bool vrf, bool kind, bool port)
	{
		yield return string.Empty;
		if (vrf)
		{
			foreach (string rest in ReceiverOptions(false, kind, port))
			{
				yield return "vrf <any> " + rest;
			}
		}

		if (kind)
		{
			foreach (string rest in ReceiverOptions(vrf, false, port))
			{
				yield return "traps " + rest;
				yield return "informs " + rest;
			}
		}

		if (port)
		{
			foreach (string rest in ReceiverOptions(vrf, kind, false))
			{
				yield return "udp-port <any> " + rest;
			}
		}
	}

	private static string Build()
	{
		List<string> rules = [];
		AddCiscoIos(rules);
		AddAristaEos(rules);
		AddVyos(rules);

		return $$"""
			{
				"id": "goldbull-baseline",
				"version": "1.0",
				"rules": [
			{{string.Join(",\n", rules)}}
				]
			}
			""";
	}
}

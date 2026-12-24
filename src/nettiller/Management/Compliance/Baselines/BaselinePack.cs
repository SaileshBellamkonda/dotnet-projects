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
	/// <summary>Gets the rule pack.</summary>
	internal static string Json { get; } = Build();

	// Each part adds the rules of its platform, as objects with commas between them.
	static partial void AddCiscoIos(List<string> rules);

	static partial void AddAristaEos(List<string> rules);

	static partial void AddVyos(List<string> rules);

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

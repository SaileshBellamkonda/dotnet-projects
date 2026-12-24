// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// The rule pack that the package ships, as the JSON that the loader of the compliance package reads. It is part of the source, so that nothing has to be found in the assembly at run time.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class BaselinePack
{
	internal const string JSON = """
		{
			"id": "goldbull-baseline",
			"version": "1.0",
			"rules": []
		}
		""";
}

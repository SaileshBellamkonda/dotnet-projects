// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The xunit collection of the tests that wait for the activity limit. Its classes run one after another and never beside another collection of the assembly, so the
/// startup burst of a whole-project run, which can overtake a limit of a few seconds, is over before they begin.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers collection definitions by scanning public types.")]
public sealed class ActivityLimitCollectionDefinition
{
	/// <summary>The collection name.</summary>
	public const string NAME = "ActivityLimit";
}

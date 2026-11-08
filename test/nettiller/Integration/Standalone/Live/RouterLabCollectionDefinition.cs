// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The xunit collection of the router classes of the live tier. Its classes run one after another and never beside another collection of the assembly, so no two router labs are up at the same time in
/// this process and no lab row runs under the load of the rest of the suite; other processes are kept apart by the deploy lock.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers collection definitions by scanning public types.")]
public sealed class RouterLabCollectionDefinition
{
	/// <summary>The collection name.</summary>
	public const string NAME = "RouterLab";
}

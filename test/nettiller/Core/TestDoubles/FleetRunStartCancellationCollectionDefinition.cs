// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Keeps the tests that cancel a fleet run while it starts from running in parallel with any other test.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers collection definitions by scanning public types.")]
public sealed class FleetRunStartCancellationCollectionDefinition
{
	/// <summary>
	/// The name of the collection.
	/// </summary>
	public const string NAME = "Fleet run start cancellation";
}

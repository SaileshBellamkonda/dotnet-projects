// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Groups the tests that change <see cref="LogCulture.Current"/>, the ambient culture or the AppContext data so they never run in parallel.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers collection definitions by scanning public types.")]
public sealed class LogCultureCollectionDefinition
{
	/// <summary>
	/// The name of the collection.
	/// </summary>
	public const string NAME = CultureScope.COLLECTION_NAME;
}

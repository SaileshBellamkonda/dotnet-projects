// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// A pool whose idle connections hold device slots that another caller can ask for.
/// </summary>
internal interface IIdleSessionHolder
{
	/// <summary>Gets whether an idle connection of the pool holds a slot under a lease key.</summary>
	/// <param name="leaseKey">The key of the lease, in any case.</param>
	/// <returns><see langword="true"/> when at least one idle connection holds a slot of the key now.</returns>
	bool HasIdleOf(string leaseKey);

	/// <summary>Closes the idle connections of the pool that hold a slot under a lease key, whatever their credentials.</summary>
	/// <param name="leaseKey">The key of the lease, in any case.</param>
	/// <returns>A task that completes when the connections are closed and their slots released. It never throws.</returns>
	ValueTask CloseIdleOfAsync(string leaseKey);
}

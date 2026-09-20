// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of an inventory source, stated by its harness. Every flag defaults to the behaviour of a source with nothing behind it that can fail.
/// </summary>
public sealed class DeviceInventorySourceContractCapabilities
{
	/// <summary>Gets whether the harness can make the source fail to list.</summary>
	/// <value>
	/// <see langword="false"/> by default. A source over a list in memory cannot fail. When it is <see langword="true"/>, <see cref="IDeviceInventorySourceContractHarness.CreateSourceThatCannotListAsync"/> returns a source of the same
	/// implementation that cannot give a listing (a file that is missing, a section that has the wrong shape), and the scenario of the failing listing runs.
	/// </value>
	public bool CanFail { get; init; }
}

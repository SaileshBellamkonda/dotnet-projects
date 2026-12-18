// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>A store over the database of the collection, on the system clock: the grants expire on the clock of the database.</summary>
/// <param name="dataSource">The database with the scripts applied; the fixture owns it.</param>
internal sealed class LeaseStoreContractHarness(NpgsqlDataSource dataSource) : ILeaseStoreContractHarness
{
	/// <inheritdoc/>
	public LeaseStoreContractCapabilities Capabilities { get; } = new()
	{
		IsSharedAcrossProcesses = true,
		ExpiresInRealTime = true,
	};

	/// <inheritdoc/>
	public IDeviceLeaseStore Store { get; } = new PostgreSqlLeaseStore(dataSource);

	/// <inheritdoc/>
	public TimeProvider TimeProvider => TimeProvider.System;

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

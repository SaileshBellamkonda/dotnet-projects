// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// What an <see cref="IDeviceLeaseStore"/> granted for a <see cref="DeviceLeaseClaim"/>: the slots it holds for the caller, the fencing token of the grant and how long the grant lasts without a renewal.
/// </summary>
/// <remarks>
/// <para>
/// The grant is the handle for <see cref="IDeviceLeaseStore.RenewAsync"/> and <see cref="IDeviceLeaseStore.ReleaseAsync"/>. <see cref="FenceToken"/> identifies it: a store never lets the grant of an earlier holder touch the
/// slots of a later one, so a renewal or a release of a lapsed grant changes nothing for its successor. The grant carries a duration and no point in time: the store judges expiry on its own clock, and the coordinator
/// derives the interval of its renewals from <see cref="Ttl"/>. Instances are immutable; build one with an object initializer.
/// </para>
/// </remarks>
public sealed record DeviceLeaseGrant
{
	/// <summary>Gets the key of the device the slots are for, as the claim named it.</summary>
	/// <value>The key of the claim.</value>
	public required string Key { get; init; }

	/// <summary>Gets how many slots the grant holds.</summary>
	/// <value>At least 1, and at most the slots of the claim and the capacity of the key: a claim for more slots than the capacity is granted the capacity.</value>
	public required int Slots { get; init; }

	/// <summary>Gets the fencing token of the grant.</summary>
	/// <value>A number of at least 1 that is greater than the token of every earlier grant of the same key, also after
	/// those grants were released or lapsed, and that differs from the token of every grant that is held at the same time.
	/// The token 0 is never given: it marks a lease that no store gave (<see cref="DeviceLease.FenceToken"/>), and the
	/// coordinator treats a grant with a token below 1 as an answer of an unavailable store.</value>
	public required long FenceToken { get; init; }

	/// <summary>Gets how long the grant lasts without a renewal, counted from the grant and from each renewal.</summary>
	/// <value>A positive duration. The store may grant less than the claim asked for; the coordinator renews at a third of this duration.</value>
	public required TimeSpan Ttl { get; init; }
}

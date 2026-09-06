// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The answer of an <see cref="IDeviceLeaseStore"/> to a claim: the slots were granted, or there is no room now.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="DeviceLeaseAcquisitionStatus.Granted"/> answer carries the <see cref="Grant"/>; a <see cref="DeviceLeaseAcquisitionStatus.Busy"/> answer carries none. <see cref="RetryAfter"/> lets a store say when
/// asking again can change the answer (for example when the earliest grant of the key lapses), so a coordinator polls less often; a store that has no such hint leaves it <see langword="null"/>. The coordinator
/// never waits longer than its own poll interval, because a holder in another process can release at any time. A coordinator treats an answer that contradicts its status (a granted answer without a grant) as an
/// unavailable store. Instances are immutable; build one with an object initializer.
/// </para>
/// </remarks>
public sealed record DeviceLeaseAcquisition
{
	/// <summary>Gets whether the slots were granted.</summary>
	/// <value>One of the values of <see cref="DeviceLeaseAcquisitionStatus"/>.</value>
	public required DeviceLeaseAcquisitionStatus Status { get; init; }

	/// <summary>Gets the grant of a granted answer.</summary>
	/// <value>The grant when <see cref="Status"/> is <see cref="DeviceLeaseAcquisitionStatus.Granted"/>; <see langword="null"/> otherwise.</value>
	public DeviceLeaseGrant? Grant { get; init; }

	/// <summary>Gets when asking again can change the answer of a busy status.</summary>
	/// <value>A duration that is not negative, or <see langword="null"/> when the store gives no hint. Ignored for a granted answer.</value>
	public TimeSpan? RetryAfter { get; init; }
}

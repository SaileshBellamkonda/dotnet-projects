// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The fault that a <see cref="InMemoryDevice"/> shows around a commit: the point at which a failure leaves a client unsure whether its change took effect.
/// </summary>
/// <remarks>
/// A fault applies to every commit that the device is given while it is set, closes every connection to the device (a fault of the device and not of one channel), and leaves the device itself intact: its state is what the test then reads
/// from the properties of the device, so the test can prove what a failed commit did and did not change. A <c>commit check</c> is not a commit and is never faulted.
/// </remarks>
public enum InMemoryDeviceFault
{
	/// <summary>The device is healthy: a commit is applied and answered.</summary>
	None = 0,

	/// <summary>The device closes every connection when the commit arrives, before it applies anything: the candidate is untouched, the running configuration is as it was, and the commit is never answered.</summary>
	DropBeforeCommit,

	/// <summary>The device applies the commit and then closes every connection before it answers: the candidate is running, and the commit is never answered.</summary>
	DropAfterCommit,
}

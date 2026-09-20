// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a capability provider, stated by its harness.
/// </summary>
public sealed class DeviceCapabilityProviderContractCapabilities
{
	/// <summary>Gets whether asking the provider again for the same lease returns the same facility.</summary>
	/// <value><see langword="true"/> by default: a facility that belongs to a connection (the SSH channel provider is the connection's) is the same object each time. A provider that builds a new facility per call clears the flag.</value>
	public bool ReturnsTheSameFacilityPerLease { get; init; } = true;

	/// <summary>Gets whether the provider awaits something that a cancellation token can interrupt.</summary>
	/// <value><see langword="false"/> by default: a provider that answers synchronously may ignore the token. When <see langword="true"/>, a call with a cancelled token must throw <see cref="OperationCanceledException"/>.</value>
	public bool ObservesCancellation { get; init; }
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// A call for an endpoint of one device: which device, which protocol, and how to connect.
/// </summary>
/// <remarks>The members are not checked when they are set. The operation that takes the request refuses one that breaks a rule before it connects.</remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record DeviceEndpointRequest
{
	/// <summary>Gets the device. Its host, port, device key, actor, credentials and device type apply; the device type names the platform, and a set one is not blank. The port replaces the default port of the protocol.</summary>
	public required DeviceTarget Target { get; init; }

	/// <summary>Gets the protocol of the endpoint.</summary>
	public required DeviceEndpointDescriptor Descriptor { get; init; }

	/// <summary>Gets the pool to count in instead of the one of the descriptor, for example a pool of long-lived streams. It has the shape of a protocol key.</summary>
	public string? PoolGroup { get; init; }

	/// <summary>Gets the step that connects.</summary>
	public required DeviceEndpointConnect Connect { get; init; }

	/// <summary>Gets a value indicating whether the connected lease is kept in the endpoint pool for the next call. It cannot be set for a protocol that guards every operation.</summary>
	/// <remarks>A pooled connection is served to a later request with the same device identity, protocol, device type, credentials and pool group, whatever its <see cref="Connect"/> step. A package whose connect step depends on anything else must leave this off.</remarks>
	public bool Reuse { get; init; }

	/// <summary>Gets a value indicating whether the call goes on when the lease store fails, which is for probes only.</summary>
	public bool FailOpenOnLeaseStoreFailure { get; init; }

	/// <summary>Lists what breaks a rule of the members. Each text begins with the name of the member and quotes no value.</summary>
	/// <returns>The problems, empty when the request is usable.</returns>
	internal IReadOnlyList<string> Validate()
	{
		List<string> problems = [];
		if (string.IsNullOrWhiteSpace(Target.Host))
		{
			problems.Add($"{nameof(DeviceTarget.Host)} is blank.");
		}

		if (Target.Port is < 1 or > 65535)
		{
			problems.Add($"{nameof(DeviceTarget.Port)} is not 1 to 65535.");
		}

		if (Target.DeviceType is not null && string.IsNullOrWhiteSpace(Target.DeviceType))
		{
			problems.Add($"{nameof(DeviceTarget.DeviceType)} is blank.");
		}

		if (PoolGroup is not null && !ProtocolKeys.IsValid(PoolGroup))
		{
			problems.Add($"{nameof(PoolGroup)} is not 1 to 32 lower-case ASCII letters, digits or hyphens that start with a letter.");
		}

		if (Reuse && Descriptor.GuardEveryOperation)
		{
			problems.Add($"{nameof(Reuse)} cannot be set for a protocol that guards every operation.");
		}

		return problems;
	}
}

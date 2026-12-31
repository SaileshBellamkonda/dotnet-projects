// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// Extension methods that add the SNMP protocol to a credential domain of a NetTiller registration.
/// </summary>
/// <remarks>
/// SNMP is an endpoint protocol: it is offered beside the session protocol of the domain and selects none. The verb records itself for the credential domain of the builder on the management-capability seam, with the key
/// <c>snmp</c> and the name of this assembly as the owner.
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseSnmpProtocol();
/// </code>
/// </example>
public static class SnmpBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Protocol.Snmp";

	private const string KEY = "snmp";

	// The agent port of RFC 3417 section 3.
	private const int DEFAULT_PORT = 161;

	private const int DEFAULT_CAPACITY = 4;

	// UDP keeps no connection state, so each operation is guarded as one connection attempt.
	private static readonly DeviceEndpointDescriptor _descriptor = new()
	{
		Key = KEY,
		TelemetryName = KEY,
		DefaultPort = DEFAULT_PORT,
		Carrier = EndpointCarrier.Own,
		NetworkTransport = EndpointNetworkTransport.Udp,
		AcceptedSecrets = TransportSecretKinds.Password,
		LeaseGroup = KEY,
		DefaultCapacity = DEFAULT_CAPACITY,
		GuardEveryOperation = true,
	};

	/// <summary>Adds SNMP to the credential domain.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Calling the method again for the same domain adds nothing further.</remarks>
	public static INetTillerBuilder UseSnmpProtocol(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddEndpointProtocol(OWNER, _descriptor);
	}
}

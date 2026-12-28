// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The endpoint descriptor of NETCONF over TLS.</summary>
internal static class NetConfDescriptor
{
	private const int DEFAULT_CAPACITY = 1;

	/// <summary>Gets the descriptor that <c>UseNetConfProtocol</c> adds.</summary>
	/// <remarks>
	/// A session is connection-oriented, so single operations are not guarded and the pool holds one session by default. The telemetry name leaves out the carrier, so that a second carrier reports the same protocol.
	/// </remarks>
	internal static DeviceEndpointDescriptor Instance { get; } = Create(TransportSecretKinds.ClientCertificate);

	/// <summary>Gets the descriptor of a call whose client certificate the caller supplies: the credentials hold no secret, so none is asked for.</summary>
	internal static DeviceEndpointDescriptor CallerCertificate { get; } = Create(TransportSecretKinds.None);

	private static DeviceEndpointDescriptor Create(TransportSecretKinds acceptedSecrets) => new()
	{
		Key = NetConfOptions.PROTOCOL_KEY,
		TelemetryName = "netconf",
		DefaultPort = NetConfOptions.DEFAULT_PORT,
		Carrier = EndpointCarrier.Own,
		NetworkTransport = EndpointNetworkTransport.Tcp,
		AcceptedSecrets = acceptedSecrets,
		DefaultCapacity = DEFAULT_CAPACITY,
		GuardEveryOperation = false,
		SupportsDeviceDetection = true,
		PayloadRedaction = false,

		// Each discards or replaces configuration, or ends the session of someone else. A copy to running is in it, so the name is.
		DangerousOperations = [NetConfOperations.KILL_SESSION, NetConfOperations.DELETE_CONFIG, NetConfOperations.DISCARD_CHANGES, NetConfOperations.COPY_CONFIG],
	};
}

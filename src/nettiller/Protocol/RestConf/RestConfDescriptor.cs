// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>The endpoint descriptor of RESTCONF.</summary>
internal static class RestConfDescriptor
{
	private const int DEFAULT_CAPACITY = 4;

	/// <summary>Gets the descriptor that <c>UseRestConfProtocol</c> adds.</summary>
	/// <remarks>RESTCONF keeps no connection state, so each operation is guarded. <see cref="DeviceEndpointDescriptor.PayloadRedaction"/> stays off until the package redacts its typed payloads.</remarks>
	internal static DeviceEndpointDescriptor Instance { get; } = new()
	{
		Key = RestConfOptions.PROTOCOL_KEY,
		DefaultPort = RestConfOptions.DEFAULT_PORT,
		Carrier = EndpointCarrier.Own,
		NetworkTransport = EndpointNetworkTransport.Tcp,
		AcceptedSecrets = TransportSecretKinds.Token | TransportSecretKinds.ClientCertificate | TransportSecretKinds.Password,
		DefaultCapacity = DEFAULT_CAPACITY,
		GuardEveryOperation = true,
		SupportsDeviceDetection = true,
	};
}

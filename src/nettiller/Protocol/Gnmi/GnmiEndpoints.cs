// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.Gnmi;

/// <summary>The endpoint descriptors of the gNMI package.</summary>
internal static class GnmiEndpoints
{
	private const string GNMI_KEY = "gnmi";

	// A common choice, not a standard assignment.
	private const int DEFAULT_PORT = 9339;

	private const int DEFAULT_CAPACITY = 1;

	/// <summary>Gets the descriptor that <c>UseGnmiProtocol</c> adds.</summary>
	internal static DeviceEndpointDescriptor Gnmi { get; } = new()
	{
		Key = GNMI_KEY,
		TelemetryName = GNMI_KEY,
		DefaultPort = DEFAULT_PORT,
		Carrier = EndpointCarrier.Own,
		NetworkTransport = EndpointNetworkTransport.Tcp,
		AcceptedSecrets = TransportSecretKinds.Password | TransportSecretKinds.Token | TransportSecretKinds.ClientCertificate,
		LeaseGroup = GNMI_KEY,
		DefaultCapacity = DEFAULT_CAPACITY,
		PayloadRedaction = false,
	};
}

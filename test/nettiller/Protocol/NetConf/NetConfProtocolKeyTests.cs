// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of <see cref="NetConfOptions.PROTOCOL_KEY"/> and the port the package owns, and that the descriptor agrees with them.
/// </summary>
public sealed partial class NetConfProtocolKeyTests
{
	// The grammar of a protocol key, spelled out so that the test does not depend on the implementation that checks it: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.
	[GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant)]
	private static partial Regex KeyGrammar();

	/// <summary>
	/// Verifies the value of the protocol key and of the default port (RFC 7589 section 7: the registered port of netconf-tls is 6513).
	/// </summary>
	[Fact]
	public void ProtocolKey_OfNetConf_IsNetConfTls_AndSatisfiesTheKeyGrammar()
	{
		// Act
		string key = NetConfOptions.PROTOCOL_KEY;

		// Assert
		Assert.Equal("netconf-tls", key);
		Assert.Matches(KeyGrammar(), key);
		Assert.Equal(6513, NetConfOptions.DEFAULT_PORT);
	}

	/// <summary>
	/// Verifies that the descriptor is built from the constants of the package and reports the protocol without its carrier in telemetry.
	/// </summary>
	[Fact]
	public void Descriptor_OfNetConf_AgreesWithTheConstants()
	{
		// Act
		DeviceEndpointDescriptor descriptor = NetConfDescriptor.Instance;

		// Assert
		Assert.Equal(NetConfOptions.PROTOCOL_KEY, descriptor.Key);
		Assert.Equal(NetConfOptions.DEFAULT_PORT, descriptor.DefaultPort);
		Assert.Equal("netconf", descriptor.TelemetryName);
	}

	/// <summary>
	/// Verifies what signs in: the client certificate alone (RFC 7589 section 2, mutual authentication), and no user name, because the server maps the certificate to one (section 7). The descriptor of a call with a certificate of the
	/// caller differs only in asking for no secret.
	/// </summary>
	[Fact]
	public void Descriptor_OfNetConf_AuthenticatesWithAClientCertificate()
	{
		DeviceEndpointDescriptor descriptor = NetConfDescriptor.Instance;
		DeviceEndpointDescriptor supplied = NetConfDescriptor.CallerCertificate;

		Assert.Equal(TransportSecretKinds.ClientCertificate, descriptor.AcceptedSecrets);
		Assert.False(descriptor.RequiresUsername);
		Assert.Null(descriptor.LeaseGroup);
		Assert.Equal(1, descriptor.DefaultCapacity);
		Assert.Equal(TransportSecretKinds.None, supplied.AcceptedSecrets);
		Assert.Equal(
			(descriptor.Key, descriptor.DefaultPort, descriptor.TelemetryName, descriptor.DefaultCapacity, descriptor.LeaseGroup),
			(supplied.Key, supplied.DefaultPort, supplied.TelemetryName, supplied.DefaultCapacity, supplied.LeaseGroup));
		Assert.Equal(descriptor.DangerousOperations, supplied.DangerousOperations);
	}
}

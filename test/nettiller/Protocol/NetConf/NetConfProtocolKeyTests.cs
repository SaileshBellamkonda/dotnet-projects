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
}

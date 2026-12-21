// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of <see cref="RestConfOptions.PROTOCOL_KEY"/> and the port the package owns, and that the descriptor agrees with them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RestConfProtocolKeyTests
{
	// The grammar of a protocol key, spelled out so that the test does not depend on the implementation that checks it: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.
	[GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant)]
	private static partial Regex KeyGrammar();

	/// <summary>
	/// Verifies the value of the protocol key and of the default port (RFC 8040 section 2: HTTPS, port 443).
	/// </summary>
	[Fact]
	public void ProtocolKey_OfRestConf_IsRestConf_AndSatisfiesTheKeyGrammar()
	{
		// Act
		string key = RestConfOptions.PROTOCOL_KEY;

		// Assert
		Assert.Equal("restconf", key);
		Assert.Matches(KeyGrammar(), key);
		Assert.Equal(443, RestConfOptions.DEFAULT_PORT);
	}

	/// <summary>
	/// Verifies that the descriptor of the protocol is built from the constants of the package.
	/// </summary>
	[Fact]
	public void Descriptor_OfRestConf_AgreesWithTheConstants()
	{
		// Act
		DeviceEndpointDescriptor descriptor = RestConfDescriptor.Instance;

		// Assert
		Assert.Equal(RestConfOptions.PROTOCOL_KEY, descriptor.Key);
		Assert.Equal(RestConfOptions.DEFAULT_PORT, descriptor.DefaultPort);
		Assert.Null(descriptor.TelemetryName);
	}
}

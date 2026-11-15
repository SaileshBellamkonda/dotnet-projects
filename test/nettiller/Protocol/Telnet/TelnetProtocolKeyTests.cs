// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Tests of <see cref="TelnetOptions.PROTOCOL_KEY"/>: the value, the key grammar, the place that takes the protocol key from the constant (the name of the transport factory), the places that agree with it by value (the key of the descriptor
/// of the protocol and its telemetry tag), and that the Telnet key of the test vocabulary of the test kit is the one the package owns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TelnetProtocolKeyTests
{
	// The grammar of a protocol key, spelled out so that the test does not depend on the implementation that checks it: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.
	[GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant)]
	private static partial Regex KeyGrammar();

	/// <summary>
	/// Verifies the value of the protocol key of Telnet.
	/// </summary>
	[Fact]
	public void ProtocolKey_OfTelnet_IsTelnet()
	{
		// Act
		string key = TelnetOptions.PROTOCOL_KEY;

		// Assert
		Assert.Equal("telnet", key);
	}

	/// <summary>
	/// Verifies that the protocol key satisfies the key grammar, both as it is spelled out and as the core enforces it when it builds a descriptor with that key.
	/// </summary>
	[Fact]
	public void ProtocolKey_OfTelnet_SatisfiesTheKeyGrammar()
	{
		// Act
		string key = TelnetOptions.PROTOCOL_KEY;
		Exception? refusal = Record.Exception(() => TransportDescriptor.ForCustom(key));

		// Assert
		Assert.Matches(KeyGrammar(), key);
		Assert.Null(refusal);
	}

	/// <summary>
	/// Verifies that the name of the transport factory is the protocol key.
	/// </summary>
	[Fact]
	public void Factory_Name_IsTheProtocolKey()
	{
		// Arrange
		TelnetTransportFactory factory = new(static () => new TelnetOptions());

		// Act
		string name = factory.Name;

		// Assert
		Assert.Equal(TelnetOptions.PROTOCOL_KEY, name);
	}

	/// <summary>
	/// Verifies that the descriptor of the protocol and its telemetry tag agree with the protocol key.
	/// </summary>
	[Fact]
	public void Descriptor_OfTelnet_AgreesWithTheProtocolKey_InItsKey_AndItsTelemetryTag()
	{
		// Act
		TransportDescriptor descriptor = TelnetTransportFactory.Descriptor;

		// Assert
		Assert.Equal("telnet", descriptor.Key);
		Assert.Equal(TelnetOptions.PROTOCOL_KEY, descriptor.TelemetryName);
	}

	/// <summary>
	/// Verifies that the Telnet vocabulary of the test kit is the key the package owns, and that the descriptor of the protocol carries it.
	/// </summary>
	[Fact]
	public void TestProtocols_Telnet_IsTheKeyOfThePackage_AndOfItsDescriptor()
	{
		// Act
		string key = TestProtocols.TELNET;
		string descriptorKey = TelnetTransportFactory.Descriptor.Key;

		// Assert
		Assert.Equal("telnet", key);
		Assert.Equal("telnet", descriptorKey);
	}
}

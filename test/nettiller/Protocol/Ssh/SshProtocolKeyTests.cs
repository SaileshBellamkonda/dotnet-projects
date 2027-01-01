// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of <see cref="SshOptions.PROTOCOL_KEY"/>: the value, the key grammar, the places that take the protocol key from the constant (the name of the transport factory, and the key under which <c>UpdateSshProtocol</c> finds the selected protocol),
/// and the places that agree with it by value (the key of the descriptor of the protocol, its telemetry tag, and the selection record of the feature log).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SshProtocolKeyTests
{
	private const string SSH_OWNER = "GoldBull.NetTiller.Protocol.Ssh";

	// The grammar of a protocol key, spelled out so that the test does not depend on the implementation that checks it: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.
	[GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant)]
	private static partial Regex KeyGrammar();

	/// <summary>
	/// Verifies the value of the protocol key of SSH.
	/// </summary>
	[Fact]
	public void ProtocolKey_OfSsh_IsSsh()
	{
		// Act
		string key = SshOptions.PROTOCOL_KEY;

		// Assert
		Assert.Equal("ssh", key);
	}

	/// <summary>
	/// Verifies that the protocol key satisfies the key grammar, both as it is spelled out and as the core enforces it when it builds a descriptor with that key.
	/// </summary>
	[Fact]
	public void ProtocolKey_OfSsh_SatisfiesTheKeyGrammar()
	{
		// Act
		string key = SshOptions.PROTOCOL_KEY;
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
		SshTransportFactory factory = new(static () => new SshOptions(), SshHarness.Stack);

		// Act
		string name = factory.Name;

		// Assert
		Assert.Equal(SshOptions.PROTOCOL_KEY, name);
	}

	/// <summary>
	/// Verifies that the descriptor of the protocol and its telemetry tag agree with the protocol key.
	/// </summary>
	[Fact]
	public void Descriptor_OfSsh_AgreesWithTheProtocolKey_InItsKey_AndItsTelemetryTag()
	{
		// Act
		TransportDescriptor descriptor = SshTransportFactory.Descriptor;

		// Assert
		Assert.Equal("ssh", descriptor.Key);
		Assert.Equal(SshOptions.PROTOCOL_KEY, descriptor.TelemetryName);
	}

	/// <summary>
	/// Verifies that the verbs record themselves in the feature log under the protocol key: the selection, and the update of the options of the active protocol.
	/// </summary>
	[Fact]
	public void TheVerbs_RecordThemselves_UnderTheProtocolKey()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();

		// Act
		_ = builder.UpdateSshProtocol(static options => options.MaxConcurrentChannels = 8);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureRecord[] history = [.. provider.GetRequiredService<FeatureCatalog>().History.Where(static record => record.Seam == FeatureSeams.SESSION_PROTOCOL)];
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, SshOptions.PROTOCOL_KEY, FeatureAction.Selected, FeatureScope.Domain, null, SSH_OWNER),
				new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, SshOptions.PROTOCOL_KEY, FeatureAction.Updated, FeatureScope.Domain, null, SSH_OWNER),
			],
			history);
	}
}

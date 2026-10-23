// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the rule that the names which reach the feature log have a fixed shape, so that they can be part of a finding and of a message without quoting anything a developer did not choose: the protocol name is the
/// <see cref="TransportDescriptor.Key"/> of the descriptor, which has its own grammar, and <c>UseCustomProtocol</c> refuses an owner outside the grammar of the feature names before it registers or records anything.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureTransportNameTests
{
	private const string OWNER = "Acme.Names";

	/// <summary>
	/// Verifies that a protocol name of lower-case letters, digits and hyphens is registered and recorded as selected under that name and the owner that was given.
	/// </summary>
	/// <param name="name">A valid protocol name.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("acme-link")]
	[InlineData("a1-b2")]
	[InlineData("x")]
	public void UseCustomProtocol_WithAValidProtocolName_RecordsItUnderThatName(string name)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(name), new NamedFactory(name));

		// Assert
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, name, FeatureAction.Selected, FeatureScope.Domain, null, OWNER), record);
	}

	/// <summary>
	/// Verifies that a protocol name outside the grammar of a protocol key cannot be turned into a descriptor, with an <see cref="ArgumentException"/> that does not repeat the name, so that nothing reaches the verb.
	/// </summary>
	/// <param name="name">A protocol name that is not valid.</param>
	[Theory]
	[InlineData("secret value")]
	[InlineData("secret/value")]
	[InlineData("secret\nvalue")]
	[InlineData("Secret")]
	[InlineData("secret_value")]
	[InlineData("secret.value")]
	[InlineData("sécret")]
	public void ForCustom_WithAProtocolNameOutsideTheGrammar_ThrowsWithoutTheName(string name)
	{
		// Arrange
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => TransportDescriptor.ForCustom(name));

		// Assert
		Assert.DoesNotContain(name, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an owner with another character is refused with an <see cref="ArgumentException"/> that does not repeat the owner, and that nothing else changes: no factory and no descriptor is registered, and the log holds no
	/// record and no finding that could quote the owner.
	/// </summary>
	/// <param name="owner">An owner that is not valid.</param>
	[Theory]
	[InlineData("secret value")]
	[InlineData("secret/value")]
	[InlineData("secret\nvalue")]
	[InlineData("secret'value")]
	[InlineData("sécret")]
	public void UseCustomProtocol_WithAnOwnerOfOtherCharacters_ThrowsWithoutTheOwner_AndRegistersAndRecordsNothing(string owner)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.UseCustomProtocol(owner, TransportDescriptor.ForCustom("acme-link"), new NamedFactory("acme-link")));

		// Assert
		Assert.DoesNotContain(owner, failure.Message, StringComparison.Ordinal);
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		Assert.Empty(log.Findings);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory) || descriptor.ServiceType == typeof(TransportDescriptor));
	}

	/// <summary>
	/// Verifies that the longest owner is 64 characters, as for any feature name, and the longest protocol name is 32 characters, as for any protocol key: one more of either is refused, and only the longer one leaves nothing behind.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithTheLongestOwnerAndProtocolName_RecordsThem_AndOneCharacterMoreIsRefused()
	{
		// Arrange
		string longestOwner = new('a', 64);
		string tooLongOwner = new('b', 65);
		string longestName = new('c', 32);
		string tooLongName = new('d', 33);
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder.UseCustomProtocol(longestOwner, TransportDescriptor.ForCustom(longestName), new NamedFactory(longestName));
		_ = Assert.Throws<ArgumentException>(() => builder.UseCustomProtocol(tooLongOwner, TransportDescriptor.ForCustom(longestName), new NamedFactory(longestName)));
		_ = Assert.Throws<ArgumentException>(() => TransportDescriptor.ForCustom(tooLongName));

		// Assert
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal(longestName, record.Key);
		Assert.Equal(longestOwner, record.Owner);
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal(longestName, Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
	}

	/// <summary>A transport factory that opens nothing.</summary>
	private sealed class NamedFactory(string name) : IDeviceTransportFactory
	{
		public string Name => name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}

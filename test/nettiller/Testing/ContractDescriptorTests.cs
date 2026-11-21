// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of <see cref="ContractProtocols"/>, the descriptions of a session protocol that the contract scenarios use when a harness names none. The package cannot reference the SSH or the Telnet package, so it holds the values of
/// those descriptors itself; these tests pin that copy, field by field, to the descriptors that the test kit builds from the constants of the protocol packages, so that the two cannot drift apart.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractDescriptorTests
{
	/// <summary>
	/// Verifies that the SSH-like description equals the one that the test kit builds for a double of SSH, in every field, and that its key and default port are the literals of the protocol.
	/// </summary>
	[Fact]
	public void SshLike_ComparedWithTheDescriptorOfTheTestKit_IsEqualInEveryField()
	{
		// Arrange
		TransportDescriptor expected = TransportDescriptor.ForSshLike();

		// Act
		TransportDescriptor actual = ContractProtocols.SshLike;

		// Assert
		Assert.Equal(expected, actual);
		Assert.Equal("ssh", actual.Key);
		Assert.Equal(22, actual.DefaultPort);
	}

	/// <summary>
	/// Verifies that the Telnet-like description equals the one that the test kit builds for a double of Telnet, in every field, and that its key and default port are the literals of the protocol.
	/// </summary>
	[Fact]
	public void TelnetLike_ComparedWithTheDescriptorOfTheTestKit_IsEqualInEveryField()
	{
		// Arrange
		TransportDescriptor expected = TransportDescriptor.ForTelnetLike();

		// Act
		TransportDescriptor actual = ContractProtocols.TelnetLike;

		// Assert
		Assert.Equal(expected, actual);
		Assert.Equal("telnet", actual.Key);
		Assert.Equal(23, actual.DefaultPort);
	}

	/// <summary>
	/// Verifies that the description of a protocol of its own equals the one that the test kit builds for the same name, in every field, and carries the name as its key.
	/// </summary>
	[Fact]
	public void Custom_ComparedWithTheDescriptorOfTheTestKit_IsEqualInEveryField()
	{
		// Arrange
		TransportDescriptor expected = TransportDescriptor.ForCustom("probe-a");

		// Act
		TransportDescriptor actual = ContractProtocols.Custom("probe-a");

		// Assert
		Assert.Equal(expected, actual);
		Assert.Equal("probe-a", actual.Key);
	}

	/// <summary>
	/// Verifies that a driver setup sample that names no protocol is opened as a session over the SSH protocol.
	/// </summary>
	[Fact]
	public void DriverSetupSample_WithoutAProtocol_IsDescribedLikeTheSshProtocol()
	{
		// Arrange
		DriverSetupSample sample = new() { DeviceType = "acme_os", Command = "show version", OpenDevice = static _ => new TransportDouble() };

		// Act
		TransportDescriptor protocol = sample.Protocol;

		// Assert
		Assert.Same(ContractProtocols.SshLike, protocol);
	}

	/// <summary>
	/// Verifies that the context of a capability lease that names no protocol describes the SSH protocol and the <c>linux</c> device type, holds the transport it was given and knows no capability.
	/// </summary>
	[Fact]
	public async Task ContractCapabilityContext_WithOnlyATransport_DescribesTheSshProtocolAndKnowsNoCapability()
	{
		// Arrange
		await using TransportDouble transport = new();
		ContractCapabilityContext context = new(transport);

		// Act
		object? capability = await context.GetCapabilityAsync<object>(TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(ContractProtocols.SshLike, context.Transport);
		Assert.Equal("linux", context.DeviceType);
		Assert.Same(transport, context.DeviceTransport);
		Assert.Null(capability);
	}
}

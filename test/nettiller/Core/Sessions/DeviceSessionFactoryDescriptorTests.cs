// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests that <see cref="DeviceSessionFactory"/> asks the descriptor of the session protocol whether a connection without a shell is possible, and nothing else: the device type names a platform only, so the kind of the connection
/// is the kind of the descriptor.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection under test owns the transport and closes it; the tests count the requests.")]
public sealed class DeviceSessionFactoryDescriptorTests
{
	private const string REFUSAL = "A connection without a shell is not available over the session protocol of this credential domain. Select a protocol that offers one with the matching Use...Protocol verb.";

	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private DeviceConnectionOptions Options(string deviceType, TransportDescriptor? descriptor) =>
		new()
		{
			Host = "device.example.com",
			Port = 2222,
			DeviceType = deviceType,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = _registry,
			Transport = descriptor,
		};

	/// <summary>
	/// Verifies that a protocol that always carries a shell is refused with the fixed text before the transport layer is asked, also for a device type of the SSH kind.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_WhenTheDescriptorHasNoShelllessConnection_ThrowsUnsupportedWithoutOpeningAnything()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike() with { SupportsShelllessConnection = false };

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectFileChannelAsync(Options("linux", descriptor), Ct));

		// Assert
		Assert.Equal(REFUSAL, failure.Message);
		Assert.Empty(ssh.Requests);
	}

	/// <summary>
	/// Verifies that a protocol that can open a connection without a shell is not refused, whatever its key, and that the transport layer is asked for the key of the descriptor.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_WhenTheDescriptorOffersIt_AsksTheTransportLayerOfTheKindOfTheDescriptor()
	{
		// Arrange
		ScriptedTransportFactory telnet = new(TestProtocols.TELNET, _time);
		DeviceSessionFactory factory = new([telnet]);
		TransportDescriptor descriptor = TransportDescriptor.ForTelnetLike() with { SupportsShelllessConnection = true };

		// Act
		await using DeviceFileConnection connection = await factory.ConnectFileChannelAsync(Options("linux", descriptor), Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(telnet.Requests);
		Assert.False(request.OpenShell);
		Assert.Equal("telnet", connection.Protocol.Key);
	}

	/// <summary>
	/// Verifies that the refusal names neither a protocol nor a device type spelling.
	/// </summary>
	[Fact]
	public void TheRefusal_NamesNoProtocol()
	{
		Assert.DoesNotContain("SSH", REFUSAL, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Telnet", REFUSAL, StringComparison.OrdinalIgnoreCase);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of how the file channel of a session is found among the registered capability providers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferProvidersTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync() =>
		await TestSessions.OpenAsync("cisco_ios", new IosFileDevice().Attach(_time), _time);

	/// <summary>
	/// Verifies that the first provider that returns a channel wins, that providers are asked in order, and that a provider that declines is skipped.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_ReturnsTheFirstChannelInRegistrationOrder()
	{
		// Arrange
		ScriptedFileTransferProvider expected = new();
		RecordingProvider declining = new(null);
		RecordingProvider first = new(expected);
		RecordingProvider second = new(new ScriptedFileTransferProvider());
		await using DeviceSession session = await OpenAsync();

		// Act
		IFileTransferProvider resolved = await FileTransferProviders.ResolveAsync([declining, first, second], session, Ct);

		// Assert
		Assert.Same(expected, resolved);
		Assert.Equal(1, declining.Calls);
		Assert.Equal(1, first.Calls);
		Assert.Equal(0, second.Calls);
	}

	/// <summary>
	/// Verifies that the context a provider sees describes the session: the device type, the protocol of the connection, and the transport it can recognize.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_PassesTheSessionToTheProvider()
	{
		// Arrange
		RecordingProvider provider = new(new ScriptedFileTransferProvider());
		await using DeviceSession session = await OpenAsync();

		// Act
		_ = await FileTransferProviders.ResolveAsync([provider], session, Ct);

		// Assert
		Assert.Equal("cisco_ios", provider.Context!.DeviceType);
		Assert.Same(session.Protocol, provider.Context.Transport);
		Assert.Same(session.Transport, provider.Context.DeviceTransport);
		Assert.Null(await provider.Context.GetCapabilityAsync<IFileTransferProvider>(Ct));
	}

	/// <summary>
	/// Verifies that no provider, or only providers that decline, is a clear error naming the way out, and that bad arguments are refused.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithoutAChannel_ThrowsUnsupported()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync();

		// Act
		DeviceUnsupportedException none = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FileTransferProviders.ResolveAsync([], session, Ct));
		DeviceUnsupportedException declined = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FileTransferProviders.ResolveAsync([new RecordingProvider(null)], session, Ct));

		// Assert
		Assert.Contains("offers no file channel", none.Message, StringComparison.Ordinal);
		Assert.Contains("Use...Protocol", none.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("plugin", none.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(none.Message, declined.Message);
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await FileTransferProviders.ResolveAsync(null!, session, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await FileTransferProviders.ResolveAsync([], (DeviceSession)null!, Ct));
	}

	/// <summary>
	/// Verifies that the context a provider sees for a connection without a session describes the connection: the device type, the protocol of the connection, and the transport it can recognize.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_ForAConnectionWithoutASession_PassesTheConnectionToTheProvider()
	{
		// Arrange
		RecordingProvider provider = new(new ScriptedFileTransferProvider());
		ScriptedDeviceTransport transport = new IosFileDevice().Attach(_time);
		DeviceFileConnection connection = DeviceFileConnection.ForTransport(transport, new DeviceConnectionOptions { Host = "device.example.com", Port = 22, DeviceType = "cisco_ios", Transport = TransportDescriptor.ForSshLike(), TimeProvider = _time }, TransportDescriptor.ForSshLike());

		// Act
		IFileTransferProvider resolved = await FileTransferProviders.ResolveAsync([provider], connection, Ct);

		// Assert
		Assert.NotNull(resolved);
		Assert.Equal("cisco_ios", provider.Context!.DeviceType);
		Assert.Equal("ssh", provider.Context.Transport.Key);
		Assert.Same(transport, provider.Context.DeviceTransport);
		Assert.Null(await provider.Context.GetCapabilityAsync<IFileTransferProvider>(Ct));
		await connection.DisposeAsync();
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a connection without a session gets the same clear error when nothing offers a file channel, and that a missing connection is refused.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_ForAConnectionWithoutASession_WithoutAChannel_ThrowsUnsupported()
	{
		// Arrange
		DeviceFileConnection connection = DeviceFileConnection.ForTransport(new IosFileDevice().Attach(_time), new DeviceConnectionOptions { Host = "device.example.com", Port = 22, DeviceType = "cisco_ios", Transport = TransportDescriptor.ForSshLike(), TimeProvider = _time }, TransportDescriptor.ForSshLike());

		// Act
		DeviceUnsupportedException none = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FileTransferProviders.ResolveAsync([new RecordingProvider(null)], connection, Ct));

		// Assert
		Assert.Contains("offers no file channel", none.Message, StringComparison.Ordinal);
		Assert.Contains("Use...Protocol", none.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("plugin", none.Message, StringComparison.OrdinalIgnoreCase);
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await FileTransferProviders.ResolveAsync([], (DeviceFileConnection)null!, Ct));
		await connection.DisposeAsync();
	}

	private sealed class RecordingProvider(IFileTransferProvider? result) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		public int Calls { get; private set; }

		public DeviceCapabilityContext? Context { get; private set; }

		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
		{
			Calls++;
			Context = context;
			return ValueTask.FromResult(result);
		}
	}
}

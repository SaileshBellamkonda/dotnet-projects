// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The transfer of a file: the shell and the file channel are connects, so the guard is asked for each, and a refusal of either releases what the transfer had opened.</content>
public sealed partial class ConnectionGuardTests
{
	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private static FileTransferRequest Upload(string remotePath) => new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = _archive };

	private static ConnectionGuardDecision DenyingTheFileChannel(ConnectionAttempt attempt) =>
		attempt.Purpose == ConnectionPurpose.FileChannel ? ConnectionGuardDecision.Deny(DENIED_CODE) : ConnectionGuardDecision.Allow();

	#region A platform that carries the file channel on the connection of the shell

	/// <summary>
	/// Verifies that a transfer on a platform that multiplexes opens one connection and asks the guard once, for the shell: the exec channel of an open connection is not a connect.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_OnAPlatformThatMultiplexes_AsksTheGuardOnceForTheShell()
	{
		// Arrange
		RecordingGuard guard = new();
		using TransferRig rig = new("linux", fileConnections: true, [guard]);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(ClientRig.HOST), Upload("/var/tmp/backup.tgz"), Ct);

		// Assert
		Assert.True(result.Verified);
		ConnectionAttempt attempt = Assert.Single(guard.Attempts);
		Assert.Equal(DeviceOperationKind.TransferFile, attempt.Operation.Kind);
		Assert.Equal(ConnectionPurpose.Session, attempt.Purpose);
		Assert.Equal((1, 1), (attempt.Number, attempt.MaxAttempts));
		Assert.Equal(ConnectionAttemptResult.Connected, Assert.Single(guard.Outcomes).Outcome.Result);
	}

	/// <summary>
	/// Verifies that a refusal of the shell of a transfer opens no connection, and that the lease is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WhenTheGuardRefusesTheShell_OpensNothingAndReleasesTheLease()
	{
		// Arrange
		RecordingGuard guard = RecordingGuard.Denying(ConnectionRefusal.LockedOut);
		using TransferRig rig = new("linux", fileConnections: true, [guard]);

		// Act
		DeviceAuthenticationException refusal = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.Client.TransferFileAsync(new DeviceTarget(ClientRig.HOST), Upload("/var/tmp/backup.tgz"), Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.LockoutGuard, refusal.FailureKind);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Sessions.FileConnections);
		Assert.Equal(1, rig.Leases.Releases);
	}

	#endregion

	#region A platform that needs a connection of its own for the file channel

	/// <summary>
	/// Verifies that a transfer that needs a second connection asks the guard for both, the shell first and then the file channel, each as the only attempt of its connect, and tells the guard that each connected.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_OnAPlatformThatNeedsASecondConnection_AsksTheGuardForTheShellAndTheFileChannel()
	{
		// Arrange
		RecordingGuard guard = new();
		using TransferRig rig = new("cisco_ios", fileConnections: true, [guard]);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(ClientRig.HOST), Upload("flash:/image.bin"), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal([ConnectionPurpose.Session, ConnectionPurpose.FileChannel], guard.Attempts.Select(static attempt => attempt.Purpose));
		Assert.All(guard.Attempts, static attempt => Assert.Equal((DeviceOperationKind.TransferFile, 1, 1), (attempt.Operation.Kind, attempt.Number, attempt.MaxAttempts)));
		Assert.Equal(guard.Attempts[0].CredentialFingerprint, guard.Attempts[1].CredentialFingerprint);
		Assert.Equal([ConnectionAttemptResult.Connected, ConnectionAttemptResult.Connected], guard.Outcomes.Select(static pair => pair.Outcome.Result));
		Assert.Single(rig.Sessions.FileConnections);
	}

	/// <summary>
	/// Verifies that a session factory that cannot open a connection without a shell gets the second connection as a second session, and that the guard is asked for it as the file channel.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WithASessionFactoryWithoutFileConnections_AsksTheGuardForTheSecondSessionAsTheFileChannel()
	{
		// Arrange
		RecordingGuard guard = new();
		using TransferRig rig = new("cisco_ios", fileConnections: false, [guard]);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(ClientRig.HOST), Upload("flash:/image.bin"), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal([ConnectionPurpose.Session, ConnectionPurpose.FileChannel], guard.Attempts.Select(static attempt => attempt.Purpose));
		Assert.Equal(2, rig.Sessions.Connections.Count);
	}

	/// <summary>
	/// Verifies that a refusal of the file channel closes the shell that was opened for the transfer and releases the lease, that the connection of the file channel is never opened, and that the guard was told that the
	/// shell connected.
	/// </summary>
	/// <param name="fileConnections">Whether the session factory can open a connection without a shell.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TransferFileAsync_WhenTheGuardRefusesTheFileChannel_ClosesTheShellAndReleasesTheLease(bool fileConnections)
	{
		// Arrange
		RecordingGuard guard = new() { OnEvaluate = (attempt, _) => ValueTask.FromResult(DenyingTheFileChannel(attempt)) };
		using TransferRig rig = new("cisco_ios", fileConnections, [guard]);

		// Act
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.TransferFileAsync(new DeviceTarget(ClientRig.HOST), Upload("flash:/image.bin"), Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.Equal([ConnectionPurpose.Session, ConnectionPurpose.FileChannel], guard.Attempts.Select(static attempt => attempt.Purpose));
		Assert.Equal(ConnectionAttemptResult.Connected, Assert.Single(guard.Outcomes).Outcome.Result);
		Assert.Empty(rig.Sessions.FileConnections);
		Assert.Single(rig.Sessions.Connections);
		Assert.All(rig.Sessions.Transports, static transport => Assert.True(transport.Disposed));
		Assert.Equal(1, rig.Leases.Releases);
	}

	#endregion

	/// <summary>A client over scripted Linux and IOS devices that can transfer a file, with the guards a test gives.</summary>
	private sealed class TransferRig : IDisposable
	{
		private readonly ClientRig _rig;

		private readonly List<IosFileDevice> _ios = [];

		private readonly ManualTimeProvider _time = new();

		internal TransferRig(string deviceType, bool fileConnections, IEnumerable<IConnectionGuard> guards)
		{
			Linux = new LinuxFileDevice();
			Channel = new ScriptedFileTransferProvider { OnUploaded = OnUploaded };
			Sessions = fileConnections ? new SessionsWithFileConnections(Open) : new TransferSessions(Open);
			_rig = new ClientRig(
				options =>
				{
					options.DeviceType = deviceType;
					options.Port = 22;
					options.MaxConcurrentSessionsPerDevice = 2;
				},
				sessions: Sessions,
				time: _time,
				connectionGuards: guards,
				fileTransferProviders: [new FileChannels(Channel)]);
		}

		internal LinuxFileDevice Linux { get; }

		internal ScriptedFileTransferProvider Channel { get; }

		internal TransferSessions Sessions { get; }

		internal RecordingLeaseCoordinator Leases => _rig.Leases;

		internal NetTillerClient Client => _rig.Client;

		public void Dispose() => _rig.Dispose();

		private ScriptedDeviceTransport Open(DeviceConnectionOptions options)
		{
			if (options.DeviceType != "cisco_ios")
			{
				return Linux.Attach(_time);
			}

			IosFileDevice device = new();
			_ios.Add(device);
			return device.Attach(_time);
		}

		private void OnUploaded(string remotePath, byte[] content)
		{
			if (_ios.Count > 0)
			{
				_ios[0].Files[remotePath["flash:/".Length..]] = content;
			}
			else
			{
				Linux.Receive(remotePath, content);
			}
		}
	}

	/// <summary>The scripted session factory of a transfer: the sessions of the scripted devices, recorded.</summary>
	private class TransferSessions(Func<DeviceConnectionOptions, ScriptedDeviceTransport> open) : IDeviceSessionFactory
	{
		private readonly FakeDeviceSessionFactory _inner = new(open);

		/// <summary>Gets the options of every session that was asked for, in order.</summary>
		internal IReadOnlyList<DeviceConnectionOptions> Connections => _inner.Connections;

		/// <summary>Gets the transports of the sessions that were opened, in order.</summary>
		internal IReadOnlyList<ScriptedDeviceTransport> Transports => _inner.Transports;

		/// <summary>Gets the options of every connection without a shell that was asked for, in order; always empty for a factory that cannot open one.</summary>
		internal virtual IReadOnlyList<DeviceConnectionOptions> FileConnections => [];

		/// <inheritdoc/>
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => _inner.ConnectAsync(options, cancellationToken);
	}

	/// <summary>The scripted session factory that can also open the connection of a file channel without a shell, as the default factory does.</summary>
	private sealed class SessionsWithFileConnections(Func<DeviceConnectionOptions, ScriptedDeviceTransport> open) : TransferSessions(open), IDeviceFileConnectionFactory
	{
		private readonly List<DeviceConnectionOptions> _fileConnections = [];

		/// <inheritdoc/>
		internal override IReadOnlyList<DeviceConnectionOptions> FileConnections => _fileConnections;

		/// <inheritdoc/>
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection that receives the transport owns and disposes it.")]
		public Task<DeviceFileConnection> ConnectFileChannelAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			_fileConnections.Add(options);
			return Task.FromResult(DeviceFileConnection.ForTransport(new NoShellTransport(), options, TransportDescriptor.ForSshLike()));
		}
	}

	/// <summary>The file channels the client is given: one scripted channel.</summary>
	private sealed class FileChannels(ScriptedFileTransferProvider provider) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		/// <inheritdoc/>
		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<IFileTransferProvider?>(provider);
	}

	/// <summary>The transport of a connection that has no shell: nothing to read, nothing to write.</summary>
	private sealed class NoShellTransport : IDeviceTransport
	{
		private bool _disposed;

		/// <inheritdoc/>
		public bool IsAlive => !_disposed;

		/// <inheritdoc/>
		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => throw new InvalidOperationException("A connection without a shell has nothing to write to.");

		/// <inheritdoc/>
		public string ReadAvailable() => string.Empty;

		/// <inheritdoc/>
		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		/// <inheritdoc/>
		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}

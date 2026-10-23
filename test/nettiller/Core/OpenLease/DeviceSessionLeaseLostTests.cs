// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of a lease that the coordinator loses: the lost token fires, the connection is cut at once, the lease and the session a caller kept refuse further use, and the end of the lease still closes and releases.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases are disposed by the tests; the rig disposes the client.")]
public sealed class DeviceSessionLeaseLostTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private sealed class Setup : IDisposable
	{
		public Setup(CloseBehavior behavior = CloseBehavior.Complete)
		{
			Time = new ManualTimeProvider();
			Transports = new ControlledTransportFactory(Time, behavior);
			InProcess = new InProcessDeviceLeaseCoordinator(Time);
			Coordinator = new LosableLeaseCoordinator(InProcess);
			Rig = new ClientRig(sessions: new DeviceSessionFactory([Transports]), leases: Coordinator, time: Time);
		}

		public ManualTimeProvider Time { get; }

		public ControlledTransportFactory Transports { get; }

		public InProcessDeviceLeaseCoordinator InProcess { get; }

		public LosableLeaseCoordinator Coordinator { get; }

		public ClientRig Rig { get; }

		public void Dispose() => Rig.Dispose();
	}

	/// <summary>
	/// Verifies that the lost token of the lease is the one of the coordinator, that it fires when the coordinator loses the lease, and that it does not fire before.
	/// </summary>
	[Fact]
	public async Task LostToken_FiresWhenTheCoordinatorLosesTheLease()
	{
		// Arrange
		using Setup setup = new();
		await using DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		Assert.True(lease.LostToken.CanBeCanceled);
		Assert.False(lease.LostToken.IsCancellationRequested);

		// Act
		setup.Coordinator.Lose();

		// Assert
		Assert.True(lease.LostToken.IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a lost lease refuses its session and its facilities with the same fixed exception, a connection failure.
	/// </summary>
	[Fact]
	public async Task WhenLost_TheSessionAndTheFacilitiesRefuse_WithFixedText()
	{
		// Arrange
		using Setup setup = new();
		await using DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		setup.Coordinator.Lose();

		// Assert
		DeviceConnectionException session = Assert.Throws<DeviceConnectionException>(() => lease.Session);
		DeviceConnectionException capability = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await lease.GetCapabilityAsync<LeasedFacility>(Ct));
		Assert.Equal("The device lease was lost, so its session was cut and can no longer be used.", session.Message);
		Assert.Equal(session.Message, capability.Message);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, session.FailureKind);
		Assert.True(session.IsRetriable);
	}

	/// <summary>
	/// Verifies that a lease that is lost cuts the connection: the transport is aborted, once, and a session that the caller kept fails when it is used.
	/// </summary>
	[Fact]
	public async Task WhenLost_TheConnectionIsCut_AndASessionTheCallerKeptFails()
	{
		// Arrange
		using Setup setup = new();
		await using DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		DeviceSession kept = lease.Session;
		ControlledCloseTransport transport = Assert.Single(setup.Transports.Transports);

		// Act
		setup.Coordinator.Lose();

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.False(transport.IsAlive);
		Assert.False(kept.IsAlive);
		_ = await Assert.ThrowsAnyAsync<Exception>(async () => await kept.SendCommandAsync("uname -r", cancellationToken: Ct).WaitAsync(_patience, Ct));
	}

	/// <summary>
	/// Verifies that a lease that is lost twice cuts the connection once.
	/// </summary>
	[Fact]
	public async Task WhenLostTwice_TheConnectionIsAbortedOnce()
	{
		// Arrange
		using Setup setup = new();
		await using DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		ControlledCloseTransport transport = Assert.Single(setup.Transports.Transports);

		// Act
		setup.Coordinator.Lose();
		setup.Coordinator.Lose();

		// Assert
		Assert.Equal(1, transport.AbortCalls);
	}

	/// <summary>
	/// Verifies that the end of a lost lease still closes the connection and releases the slot, without a logout (the device may belong to another holder now), and without throwing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterTheLeaseWasLost_ClosesAndReleases_WithoutWritingToTheDevice()
	{
		// Arrange
		using Setup setup = new();
		DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		ControlledCloseTransport transport = Assert.Single(setup.Transports.Transports);
		setup.Coordinator.Lose();
		int writes = transport.Inner.Writes.Count;

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Equal(writes, transport.Inner.Writes.Count);
		Assert.Equal(0, setup.InProcess.TrackedKeyCount);
		await using DeviceSessionLease next = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		Assert.True(next.Session.IsAlive);
	}

	/// <summary>
	/// Verifies that a lease that is disposed is no longer watched: losing it afterwards changes nothing.
	/// </summary>
	[Fact]
	public async Task LosingTheLease_AfterItWasDisposed_DoesNothing()
	{
		// Arrange
		using Setup setup = new();
		DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		ControlledCloseTransport transport = Assert.Single(setup.Transports.Transports);
		await lease.DisposeAsync();

		// Act
		setup.Coordinator.Lose();

		// Assert
		Assert.Equal(0, transport.AbortCalls);
	}

	/// <summary>
	/// Verifies that a lease that the coordinator grants already lost is a lost lease when the call returns: its session is refused at once.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithALeaseThatIsGrantedLost_ReturnsALostLease()
	{
		// Arrange
		using Setup setup = new();
		setup.Coordinator.GrantLost = true;

		// Act
		await using DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Assert
		Assert.True(lease.LostToken.IsCancellationRequested);
		_ = Assert.Throws<DeviceConnectionException>(() => lease.Session);
		Assert.Equal(1, Assert.Single(setup.Transports.Transports).AbortCalls);
	}

	/// <summary>
	/// Verifies that a lost lease whose close hangs still releases the slot after the close timeout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterTheLeaseWasLost_WhenTheCloseHangs_ReleasesTheSlotAfterTheCloseTimeout()
	{
		// Arrange
		using Setup setup = new(CloseBehavior.Hang);
		DeviceSessionLease lease = await setup.Rig.Client.OpenAsync(Target, cancellationToken: Ct);
		setup.Coordinator.Lose();

		// Act
		Task disposal = lease.DisposeAsync().AsTask();
		await setup.Time.AdvanceUntilCompletedAsync(disposal, setup.Rig.Options.SessionCloseTimeout);
		await disposal.WaitAsync(_patience, Ct);

		// Assert
		Assert.Equal(1, setup.Rig.Leases.Releases);
	}
}

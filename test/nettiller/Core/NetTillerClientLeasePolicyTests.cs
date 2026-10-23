// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the failure policy that the <see cref="NetTillerClient"/> asks its lease coordinator to apply when a lease store cannot be reached: the reads (a configuration read, a probe, a device type detection) ask for
/// <see cref="DeviceLeaseFailurePolicy.FailOpen"/>, and every operation that can change a device asks for <see cref="DeviceLeaseFailurePolicy.FailClosed"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientLeasePolicyTests : IDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private ClientRig Rig(FakeDeviceSessionFactory? sessions = null, IDeviceLeaseCoordinator? leases = null)
	{
		ClientRig rig = new(sessions: sessions, leases: leases, time: _time);
		_disposables.Add(rig);
		return rig;
	}

	private ClientRig RigOverAStoreThatIsDown()
	{
		FaultableLeaseStore store = new(new SimpleLeaseStore(_time)) { AcquireFailure = new InvalidOperationException("db01.corp.example refused the connection") };
		StoreBackedDeviceLeaseCoordinator coordinator = new(store, _time);
		_disposables.Add(coordinator);
		return Rig(leases: coordinator);
	}

	/// <summary>
	/// Verifies that a probe asks for a lease that falls back to the local limit when the store is down: it reads nothing and changes nothing on the device.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_AsksForAFailOpenLease()
	{
		// Arrange
		ClientRig rig = Rig();

		// Act
		_ = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailOpen, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a configuration read asks for a lease that falls back to the local limit when the store is down.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_AsksForAFailOpenLease()
	{
		// Arrange
		ClientRig rig = Rig();
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["show cfg"] = ["hostname r1"];

		// Act
		_ = await rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg" }, Ct);

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailOpen, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a device type detection asks for a lease that falls back to the local limit when the store is down.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_AsksForAFailOpenLease()
	{
		// Arrange
		ClientRig rig = Rig(new FakeDeviceSessionFactory(_ => DetectionDevices.Vyos.Attach(_time)));

		// Act
		_ = await rig.Client.DetectDeviceTypeAsync(Target, cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailOpen, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a command, which can be any command and so can change the device, asks for a lease that is refused when the store is down.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AsksForAFailClosedLease()
	{
		// Arrange
		ClientRig rig = Rig();

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a batch of commands asks for a lease that is refused when the store is down.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_AsksForAFailClosedLease()
	{
		// Arrange
		ClientRig rig = Rig();

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r"], cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that an operation of the caller's own, which the client cannot tell from a change, asks for a lease that is refused when the store is down.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_AsksForAFailClosedLease()
	{
		// Arrange
		ClientRig rig = Rig();

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a session that the caller opens and holds asks for a lease that is refused when the store is down, because the client cannot know what the caller does with it.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AsksForAFailClosedLease()
	{
		// Arrange
		ClientRig rig = Rig();

		// Act
		await using (DeviceSessionLease session = await rig.Client.OpenAsync(Target, cancellationToken: Ct))
		{
			Assert.NotNull(session);
		}

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies, through a lease coordinator that keeps its leases in a store that is down, that a probe goes on under the local limit while a command is refused with a <see cref="DeviceLeaseStoreException"/> before any
	/// connection is opened.
	/// </summary>
	[Fact]
	public async Task WhenTheLeaseStoreIsDown_AReadGoesOn_AndACommandIsRefusedBeforeAnythingIsOpened()
	{
		// Arrange
		ClientRig rig = RigOverAStoreThatIsDown();

		// Act
		DeviceProbeResult probe = await rig.Client.TestConnectionAsync(Target, Ct);
		int connectionsAfterTheProbe = rig.Transports.Requests.Count;
		DeviceLeaseStoreException refused = await Assert.ThrowsAsync<DeviceLeaseStoreException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.True(probe.Connected);
		Assert.Equal(1, connectionsAfterTheProbe);
		Assert.Equal(connectionsAfterTheProbe, rig.Transports.Requests.Count);
		Assert.DoesNotContain("db01", refused.Message, StringComparison.Ordinal);
	}
}

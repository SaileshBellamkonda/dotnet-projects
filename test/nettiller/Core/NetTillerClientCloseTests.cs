// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that <see cref="NetTillerClient"/> never keeps the per-device slot because of how a session closes: a close that never returns
/// (a lock inversion in the SSH library) is abandoned after <see cref="NetTillerOptions.SessionCloseTimeout"/> on the fake clock and the slot is released, a close
/// that throws changes nothing, and every abandoned close is logged once and counted in <c>nettiller.session.dispose.abandoned</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientCloseTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const string ABANDONED_INSTRUMENT = "nettiller.session.dispose.abandoned";

	private static readonly DeviceTarget _target = new(HOST);

	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private sealed record Harness(
		ClientRig Rig,
		ControlledCloseSessionFactory Factory,
		CapturingLogger Logger)
	{
		public NetTillerClient Client => Rig.Client;

		public int TrackedDeviceCount => Rig.InProcess!.TrackedKeyCount;

		public MeterObservation Recorder => Rig.Observation;
	}

	private Harness CreateHarness(Func<int, CloseBehavior> behaviorOf)
	{
		ControlledCloseSessionFactory factory = new(_time, behaviorOf)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};
		CapturingLogger logger = new();

		// A leaked slot must fail the next operation at once instead of waiting on the fake clock: the rig does not wait for a busy device.
		ClientRig rig = new(o => o.SessionCloseTimeout = _closeTimeout, logger: logger, sessions: factory, time: _time);
		_disposables.Add(rig);
		return new Harness(rig, factory, logger);
	}

	private static async Task WaitForCloseStartedAsync(Harness harness, int index)
	{
		Assert.True(SpinWait.SpinUntil(() => harness.Factory.Transports.Count > index, TimeSpan.FromSeconds(30)), "The connection was not opened.");
		await harness.Factory.Transports[index].CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
	}

	#region SendCommandAsync

	/// <summary>
	/// Verifies the whole guarantee: while the close of a session never returns the slot stays taken, and once the close timeout elapses the operation returns
	/// its result, the slot is free, one warning is logged, the abandonment is counted with the device type as its only tag, and a second
	/// operation on the same device proceeds (the slot wait is zero, so a leaked slot would fail it with <see cref="DeviceBusyException"/>).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheSessionCloseNeverReturns_ReturnsAfterTheCloseTimeoutAndReleasesTheSlot()
	{
		// Arrange
		Harness h = CreateHarness(static index => index == 0 ? CloseBehavior.Hang : CloseBehavior.Complete);

		// Act
		Task<CommandResult> first = h.Client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		await WaitForCloseStartedAsync(h, 0);
		Assert.False(first.IsCompleted);
		Assert.Equal(1, h.TrackedDeviceCount);
		await _time.AdvanceUntilCompletedAsync(first, _closeTimeout);
		Assert.True(first.IsCompleted, "The operation must return after the close timeout.");
		CommandResult firstResult = await first;
		int trackedAfterFirst = h.TrackedDeviceCount;
		CommandResult secondResult = await h.Client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", firstResult.Output);
		Assert.Equal(0, trackedAfterFirst);
		Assert.Equal("6.8.0-generic", secondResult.Output);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Equal(2, h.Factory.Transports.Count);
		CapturedLog warning = Assert.Single(h.Logger.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Contains($"{HOST}:22", warning.Message, StringComparison.Ordinal);
		Assert.Contains("linux", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, h.Logger.AllText, StringComparison.Ordinal);
		ObservedMeasurement abandoned = Assert.Single(h.Recorder.Of(ABANDONED_INSTRUMENT));
		Assert.Equal(1, abandoned.Value);
		Assert.Equal(["device.type"], abandoned.Tags.Keys);
		Assert.Equal("linux", abandoned.Tags["device.type"]);

		h.Factory.Transports[0].CompleteClose();
	}

	/// <summary>
	/// Verifies that when the operation itself fails and the close never returns, the operation's failure (not a hang and not a close error) reaches the
	/// caller after the close timeout, and the slot is released.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationFailsAndTheCloseNeverReturns_ThrowsTheOperationFailureAndReleasesTheSlot()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);

		// Act
		Task<int> operation = h.Client.ExecuteAsync<int>(_target, static (_, _) => throw new InvalidOperationException("the operation failed"), Ct);
		await WaitForCloseStartedAsync(h, 0);
		await _time.AdvanceUntilCompletedAsync(operation, _closeTimeout);

		// Assert
		Assert.True(operation.IsCompleted, "The operation must return after the close timeout.");
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => operation);
		Assert.Equal("the operation failed", failure.Message);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Single(h.Recorder.Of(ABANDONED_INSTRUMENT));

		h.Factory.Transports[0].CompleteClose();
	}

	/// <summary>
	/// Verifies that a transport whose close throws changes nothing for the caller: the result is returned, no exception escapes, the slot is
	/// released so the next operation on the device proceeds, and nothing is logged at Warning or counted as abandoned.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheTransportCloseThrows_ReturnsTheResultAndReleasesTheSlot()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Throw);

		// Act
		CommandResult first = await h.Client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		int trackedAfterFirst = h.TrackedDeviceCount;
		CommandResult second = await h.Client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", first.Output);
		Assert.Equal("6.8.0-generic", second.Output);
		Assert.Equal(0, trackedAfterFirst);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		Assert.Empty(h.Recorder.Of(ABANDONED_INSTRUMENT));
	}

	/// <summary>
	/// Verifies that a normal close is unchanged: the result is returned, the slot is released, and no abandonment is logged or counted.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheSessionClosesNormally_RecordsNoAbandonedClose()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Complete);

		// Act
		CommandResult result = await h.Client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Equal(1, h.Factory.Transports[0].DisposeCalls);
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		Assert.Empty(h.Recorder.Of(ABANDONED_INSTRUMENT));
	}

	#endregion

	#region TestConnectionAsync

	/// <summary>
	/// Verifies that the connection probe, which goes through the same lifecycle, also returns after the close timeout and releases the slot.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheSessionCloseNeverReturns_ReturnsTheProbeAndReleasesTheSlot()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);

		// Act
		Task<DeviceProbeResult> probe = h.Client.TestConnectionAsync(_target, Ct);
		await WaitForCloseStartedAsync(h, 0);
		await _time.AdvanceUntilCompletedAsync(probe, _closeTimeout);

		// Assert
		Assert.True(probe.IsCompleted, "The probe must return after the close timeout.");
		Assert.True((await probe).Connected);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Single(h.Recorder.Of(ABANDONED_INSTRUMENT));

		h.Factory.Transports[0].CompleteClose();
	}

	#endregion
}

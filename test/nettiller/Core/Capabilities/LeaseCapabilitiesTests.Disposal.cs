// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

public sealed partial class LeaseCapabilitiesTests
{
	#region Disposal

	/// <summary>
	/// Verifies that the facilities are disposed newest first, whether they implement the asynchronous or the synchronous interface, and that one that implements neither is left alone.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesTheFacilitiesNewestFirst()
	{
		// Arrange
		_ = Provider<FacilityOne>((_, _) => Answer(new FacilityOne("first", _log)));
		_ = Provider<SyncFacility>((_, _) => Answer(new SyncFacility("second", _log)));
		_ = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		LeaseCapabilities lease = NewLease();
		_ = await lease.GetAsync<FacilityOne>(Ct);
		_ = await lease.GetAsync<SyncFacility>(Ct);
		_ = await lease.GetAsync<PlainFacility>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["dispose:second", "dispose:first"], _log.Events);
		Assert.Equal(0, lease.OwnedCount);
	}

	/// <summary>
	/// Verifies that a second disposal does nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_Twice_DisposesEachFacilityOnce()
	{
		// Arrange
		_ = Provider<FacilityOne>((_, _) => Answer(new FacilityOne("only", _log)));
		LeaseCapabilities lease = NewLease();
		_ = await lease.GetAsync<FacilityOne>(Ct);

		// Act
		await lease.DisposeAsync();
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["dispose:only"], _log.Events);
	}

	/// <summary>
	/// Verifies that a facility that fails to dispose is reported by its type name, never its message, and does not keep the older facilities from being disposed.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenAFacilityThrows_ReportsTheTypeNameOnly_AndDisposesTheOthers()
	{
		// Arrange
		FacilityTwo failing = new("failing", _log) { OnDispose = static () => throw new InvalidOperationException("secret text") };
		_ = Provider<FacilityOne>((_, _) => Answer(new FacilityOne("older", _log)));
		_ = Provider<FacilityTwo>((_, _) => Answer(failing));
		_ = Provider<FacilityThree>((_, _) => Answer(new FacilityThree("newest", _log)));
		LeaseCapabilities lease = NewLease();
		_ = await lease.GetAsync<FacilityOne>(Ct);
		_ = await lease.GetAsync<FacilityTwo>(Ct);
		_ = await lease.GetAsync<FacilityThree>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["dispose:newest", "dispose:older"], _log.Events);
		Assert.Equal(["dispose:InvalidOperationException"], _events.Events);
	}

	/// <summary>
	/// Verifies that a facility that never finishes disposing is abandoned after the close bound and reported, and does not keep the older facilities from being disposed.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task DisposeAsync_WhenAFacilityHangs_AbandonsItAfterTheCloseBound()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FacilityTwo hanging = new("hanging", _log) { OnDispose = () => never.Task };
		_ = Provider<FacilityOne>((_, _) => Answer(new FacilityOne("older", _log)));
		_ = Provider<FacilityTwo>((_, _) => Answer(hanging));
		LeaseCapabilities lease = NewLease();
		_ = await lease.GetAsync<FacilityOne>(Ct);
		_ = await lease.GetAsync<FacilityTwo>(Ct);

		// Act: the clock is advanced once, when the timer of the hanging disposal exists. Advancing it in a loop could also fire the timer of the next disposal before the thread pool ran that disposal.
		Task disposal = lease.DisposeAsync().AsTask();
		using CancellationTokenSource guard = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		guard.CancelAfter(TimeSpan.FromSeconds(30));
		while (_time.LiveTimerCount == 0)
		{
			guard.Token.ThrowIfCancellationRequested();
			await Task.Yield();
		}

		_time.Advance(_closeBound);
		await disposal.WaitAsync(guard.Token);

		// Assert
		Assert.Equal(["dispose:Abandoned"], _events.Events);
		Assert.Equal(["dispose:older"], _log.Events);
		never.SetResult();
	}

	/// <summary>
	/// Verifies that a lease built without an observer reports a failing provider to the caller only, with the same fixed text and classification, and that the missing observer is no failure of its own.
	/// </summary>
	[Fact]
	public async Task GetAsync_WithoutAnObserver_FailsTheCallerWithFixedText()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new InvalidOperationException("secret text"));
		await using LeaseCapabilities lease = NewLeaseWithoutObserver();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.DoesNotContain("secret", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lease built without an observer disposes the facilities that can be disposed, survives the one that throws, and reports nothing, because there is nobody to report to.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithoutAnObserver_DisposesWhatItCan_AndDoesNotThrow()
	{
		// Arrange
		FacilityTwo failing = new("failing", _log) { OnDispose = static () => throw new InvalidOperationException("secret text") };
		_ = Provider<FacilityOne>((_, _) => Answer(new FacilityOne("older", _log)));
		_ = Provider<FacilityTwo>((_, _) => Answer(failing));
		LeaseCapabilities lease = NewLeaseWithoutObserver();
		_ = await lease.GetAsync<FacilityOne>(Ct);
		_ = await lease.GetAsync<FacilityTwo>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["dispose:older"], _log.Events);
		Assert.Equal(0, lease.OwnedCount);
		Assert.Empty(_events.Events);
	}

	/// <summary>
	/// Verifies that a clock that cannot make the timer of the close bound does not make the disposal throw: the facility is reported once, by the type name of the failure, and the lease still ends.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheClockFails_ReportsTheFacilityOnce_AndDoesNotThrow()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FacilityTwo slow = new("slow", _log) { OnDispose = () => never.Task };
		_ = Provider<FacilityTwo>((_, _) => Answer(slow));
		LeaseCapabilities lease = new(_registry, "linux", TransportDescriptor.ForSshLike(), new IdleTransport(), new BoundedCloser(_closeBound, new FailingClock(), logger: null, "device.example.com", 22, "linux"), _events);
		_ = await lease.GetAsync<FacilityTwo>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["dispose:InvalidOperationException"], _events.Events);
		never.SetResult();
		Assert.Equal(0, lease.OwnedCount);
	}

	/// <summary>
	/// Verifies that asking a disposed lease for a facility fails with <see cref="ObjectDisposedException"/>, from outside and from a provider.
	/// </summary>
	[Fact]
	public async Task GetAsync_AfterDisposal_ThrowsObjectDisposed()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		LeaseCapabilities lease = NewLease();
		await lease.DisposeAsync();

		// Act and Assert
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await lease.GetAsync<PlainFacility>(Ct));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await lease.ResolveAsync<PlainFacility>([], Ct));
	}

	/// <summary>
	/// Verifies that a facility that arrives after the lease was disposed is disposed at once and not handed out: the lease owns nothing after its end.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhileAProviderIsResolving_DisposesTheFacilityWhenItArrives()
	{
		// Arrange
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FacilityOne late = new("late", _log);
		_ = Provider<FacilityOne>(async (_, _) =>
		{
			entered.TrySetResult();
			await release.Task;
			return late;
		});
		LeaseCapabilities lease = NewLease();
		Task<FacilityOne?> resolving = lease.GetAsync<FacilityOne>(Ct).AsTask();
		await entered.Task.WaitAsync(Ct);

		// Act
		await lease.DisposeAsync();
		release.SetResult();
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await resolving.WaitAsync(_guard, Ct));

		// Assert
		Assert.Equal(["dispose:late"], _log.Events);
		Assert.Equal(0, lease.OwnedCount);
	}

	#endregion
}

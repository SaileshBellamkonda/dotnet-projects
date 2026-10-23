// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// Tests of <see cref="LeaseCapabilities"/>: provider order, caching, concurrency, cycles, failures with fixed text, and disposal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The facilities belong to the lease under test, which disposes them; the transport is an idle double and the lease does not own it.")]
public sealed class LeaseCapabilitiesTests
{
	private static readonly TimeSpan _closeBound = TimeSpan.FromSeconds(5);

	// A regression that makes a request wait for itself fails a test after this long instead of hanging the run.
	private static readonly TimeSpan _guard = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _time = new();

	private readonly ListCapabilityRegistry _registry = new();

	private readonly RecordingCapabilityEvents _events = new();

	private readonly EventLog _log = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ValueTask<T?> Answer<T>(T? value)
		where T : class => ValueTask.FromResult(value);

	private LeaseCapabilities NewLease() =>
		new(_registry, "linux", TransportDescriptor.ForSshLike(), new IdleTransport(), new BoundedCloser(_closeBound, _time, logger: null, "device.example.com", 22, "linux"), _events);

	private LeaseCapabilities NewLeaseWithoutObserver() =>
		new(_registry, "linux", TransportDescriptor.ForSshLike(), new IdleTransport(), new BoundedCloser(_closeBound, _time, logger: null, "device.example.com", 22, "linux"));

	/// <summary>A clock that cannot make a timer, as a clock that is shut down cannot.</summary>
	private sealed class FailingClock : TimeProvider
	{
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => throw new InvalidOperationException("The clock cannot make a timer.");
	}

	private DelegateProvider<T> Provider<T>(Func<DeviceCapabilityContext, CancellationToken, ValueTask<T?>> provide)
		where T : class => (DelegateProvider<T>)_registry.Add<T>(new DelegateProvider<T>(provide));

	#region Order and caching

	/// <summary>
	/// Verifies that the providers are asked in registration order and the first that returns a value serves the lease, so a provider that declines hands over to the next.
	/// </summary>
	[Fact]
	public async Task GetAsync_TheFirstProviderThatAnswers_Wins()
	{
		// Arrange
		PlainFacility first = new();
		PlainFacility second = new();
		DelegateProvider<PlainFacility> declining = Provider<PlainFacility>(static (_, _) => Answer<PlainFacility>(null));
		DelegateProvider<PlainFacility> winner = Provider<PlainFacility>((_, _) => Answer(first));
		DelegateProvider<PlainFacility> late = Provider<PlainFacility>((_, _) => Answer(second));
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? facility = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Same(first, facility);
		Assert.Equal(1, declining.Calls);
		Assert.Equal(1, winner.Calls);
		Assert.Equal(0, late.Calls);
	}

	/// <summary>
	/// Verifies that the order is the order of registration, not the order of anything else: the same providers in the other order give the other facility.
	/// </summary>
	[Fact]
	public async Task GetAsync_ProvidersInTheOtherOrder_GiveTheOtherFacility()
	{
		// Arrange
		PlainFacility first = new();
		PlainFacility second = new();
		_ = Provider<PlainFacility>((_, _) => Answer(second));
		_ = Provider<PlainFacility>((_, _) => Answer(first));
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? facility = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Same(second, facility);
	}

	/// <summary>
	/// Verifies that "no provider offers it" is an answer too: it is null, and no provider is asked a second time for the same lease.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenEveryProviderDeclines_ReturnsNull_AndDoesNotAskAgain()
	{
		// Arrange
		DelegateProvider<PlainFacility> declining = Provider<PlainFacility>(static (_, _) => Answer<PlainFacility>(null));
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? first = await lease.GetAsync<PlainFacility>(Ct);
		PlainFacility? second = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Null(first);
		Assert.Null(second);
		Assert.Equal(1, declining.Calls);
	}

	/// <summary>
	/// Verifies that a facility nobody provides is null, not an error.
	/// </summary>
	[Fact]
	public async Task GetAsync_WithNoProviderAtAll_ReturnsNull()
	{
		// Arrange
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? facility = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Null(facility);
	}

	/// <summary>
	/// Verifies that the lease resolves a facility once and returns the same instance afterwards.
	/// </summary>
	[Fact]
	public async Task GetAsync_Repeated_ReturnsTheSameInstance_AndAsksOnce()
	{
		// Arrange
		DelegateProvider<PlainFacility> provider = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? first = await lease.GetAsync<PlainFacility>(Ct);
		PlainFacility? second = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.NotNull(first);
		Assert.Same(first, second);
		Assert.Equal(1, provider.Calls);
	}

	/// <summary>
	/// Verifies that two facilities of one lease are resolved independently, each by its own providers.
	/// </summary>
	[Fact]
	public async Task GetAsync_TwoFacilities_AreResolvedIndependently()
	{
		// Arrange
		PlainFacility plain = new();
		OtherFacility other = new();
		_ = Provider<PlainFacility>((_, _) => Answer(plain));
		_ = Provider<OtherFacility>((_, _) => Answer(other));
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? one = await lease.GetAsync<PlainFacility>(Ct);
		OtherFacility? two = await lease.GetAsync<OtherFacility>(Ct);

		// Assert
		Assert.Same(plain, one);
		Assert.Same(other, two);
	}

	/// <summary>
	/// Verifies that two leases never share a facility: the cache belongs to the lease.
	/// </summary>
	[Fact]
	public async Task GetAsync_TwoLeases_GetTheirOwnFacility()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		await using LeaseCapabilities first = NewLease();
		await using LeaseCapabilities second = NewLease();

		// Act
		PlainFacility? one = await first.GetAsync<PlainFacility>(Ct);
		PlainFacility? two = await second.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.NotSame(one, two);
	}

	/// <summary>
	/// Verifies that the provider is told the device type, the protocol of the connection and the transport of the lease.
	/// </summary>
	[Fact]
	public async Task GetAsync_GivesTheProviderTheFactsOfTheLease()
	{
		// Arrange
		IdleTransport transport = new();
		string? deviceType = null;
		TransportDescriptor? protocol = null;
		IDeviceTransport? seen = null;
		_ = Provider<PlainFacility>((context, _) =>
		{
			deviceType = context.DeviceType;
			protocol = context.Transport;
			seen = context.DeviceTransport;
			return Answer(new PlainFacility());
		});
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		await using LeaseCapabilities lease = new(_registry, "cisco_ios", telnet, transport, new BoundedCloser(_closeBound, _time, logger: null, "h", 23, "cisco_ios"), _events);

		// Act
		_ = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Equal("cisco_ios", deviceType);
		Assert.Same(telnet, protocol);
		Assert.Equal("telnet", protocol?.Key);
		Assert.Same(transport, seen);
	}

	/// <summary>
	/// Verifies that a lease needs the description of the session protocol that opened it, and names the parameter that is missing.
	/// </summary>
	[Fact]
	public void New_WithoutTheProtocol_ThrowsArgumentNull()
	{
		// Arrange
		BoundedCloser closer = new(_closeBound, _time, logger: null, "device.example.com", 22, "linux");

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new LeaseCapabilities(_registry, "linux", null!, new IdleTransport(), closer));

		// Assert
		Assert.Equal("protocol", failure.ParamName);
	}

	#endregion

	#region Concurrency

	/// <summary>
	/// Verifies that two callers who ask at the same time share one resolution: the provider is asked once and both get the same instance.
	/// </summary>
	[Fact]
	public async Task GetAsync_TwoConcurrentCallers_ShareOneResolution()
	{
		// Arrange
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DelegateProvider<PlainFacility> provider = Provider<PlainFacility>(async (_, _) =>
		{
			entered.TrySetResult();
			await release.Task;
			return new PlainFacility();
		});
		await using LeaseCapabilities lease = NewLease();

		// Act
		Task<PlainFacility?> first = lease.GetAsync<PlainFacility>(Ct).AsTask();
		await entered.Task.WaitAsync(Ct);
		Task<PlainFacility?> second = lease.GetAsync<PlainFacility>(Ct).AsTask();
		release.SetResult();
		PlainFacility?[] both = await Task.WhenAll(first, second).WaitAsync(_guard, Ct);

		// Assert
		Assert.NotNull(both[0]);
		Assert.Same(both[0], both[1]);
		Assert.Equal(1, provider.Calls);
	}

	/// <summary>
	/// Verifies that a caller who waits for another resolution can be cancelled while that resolution is still running, and that the cancellation does not disturb it.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhileAnotherResolutionRuns_ObservesCancellation()
	{
		// Arrange
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_ = Provider<PlainFacility>(async (_, _) =>
		{
			entered.TrySetResult();
			await release.Task;
			return new PlainFacility();
		});
		await using LeaseCapabilities lease = NewLease();
		Task<PlainFacility?> running = lease.GetAsync<PlainFacility>(Ct).AsTask();
		using CancellationTokenSource cancel = new();

		try
		{
			await entered.Task.WaitAsync(_guard, Ct);

			// Act
			Task<OtherFacility?> waiting = lease.GetAsync<OtherFacility>(cancel.Token).AsTask();
			await cancel.CancelAsync();

			// Assert: the caller ends while the other resolution is still held.
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiting.WaitAsync(_guard, Ct));
			Assert.False(running.IsCompleted);
		}
		finally
		{
			release.TrySetResult();
		}

		Assert.NotNull(await running.WaitAsync(_guard, Ct));
	}

	#endregion

	#region A facility built on another

	/// <summary>
	/// Verifies that a provider can ask the lease for another facility, that both are resolved once, and that they are disposed newest first, so the facility that was built on another goes before it.
	/// </summary>
	[Fact]
	public async Task GetAsync_ProviderThatAsksForAnotherFacility_GetsIt_AndBothAreDisposedNewestFirst()
	{
		// Arrange
		FacilityOne lower = new("lower", _log);
		DelegateProvider<FacilityOne> lowerProvider = Provider<FacilityOne>((_, _) => Answer(lower));
		FacilityOne? seenByUpper = null;
		DelegateProvider<FacilityTwo> upperProvider = Provider<FacilityTwo>(async (context, token) =>
		{
			seenByUpper = await context.GetCapabilityAsync<FacilityOne>(token);
			return seenByUpper is null ? null : new FacilityTwo("upper", _log);
		});
		LeaseCapabilities lease = NewLease();

		// Act
		FacilityTwo? facility = await lease.GetAsync<FacilityTwo>(Ct);
		FacilityOne? again = await lease.GetAsync<FacilityOne>(Ct);
		await lease.DisposeAsync();

		// Assert
		Assert.NotNull(facility);
		Assert.Same(lower, seenByUpper);
		Assert.Same(lower, again);
		Assert.Equal(1, lowerProvider.Calls);
		Assert.Equal(1, upperProvider.Calls);
		Assert.Equal(["dispose:upper", "dispose:lower"], _log.Events);
	}

	/// <summary>
	/// Verifies that a request that leads back to a facility that is being provided is refused with an <see cref="InvalidOperationException"/> that has fixed text, instead of waiting for itself.
	/// </summary>
	[Fact]
	public async Task GetAsync_CircularRequest_FailsTheSecondRequestWithInvalidOperation()
	{
		// Arrange
		Exception? seen = null;
		_ = Provider<PlainFacility>(async (context, token) =>
		{
			OtherFacility? other = await context.GetCapabilityAsync<OtherFacility>(token);
			return other is null ? null : new PlainFacility();
		});
		_ = Provider<OtherFacility>(async (context, token) =>
		{
			try
			{
				_ = await context.GetCapabilityAsync<PlainFacility>(token);
			}
			catch (InvalidOperationException ex)
			{
				seen = ex;
			}

			return new OtherFacility();
		});
		await using LeaseCapabilities lease = NewLease();

		// Act
		PlainFacility? facility = await lease.GetAsync<PlainFacility>(Ct).AsTask().WaitAsync(_guard, Ct);

		// Assert
		Assert.NotNull(facility);
		InvalidOperationException failure = Assert.IsType<InvalidOperationException>(seen);
		Assert.Equal("The capability request is circular: a provider asked, directly or through others, for the facility it is providing.", failure.Message);
	}

	/// <summary>
	/// Verifies that a provider that asks for the facility it is providing itself is a cycle of length one.
	/// </summary>
	[Fact]
	public async Task GetAsync_ProviderThatAsksForItsOwnFacility_IsACycle()
	{
		// Arrange
		_ = Provider<PlainFacility>(async (context, token) => await context.GetCapabilityAsync<PlainFacility>(token));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct).AsTask().WaitAsync(_guard, Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.Equal(["provider:InvalidOperationException"], _events.Events);
	}

	/// <summary>
	/// Verifies that a cycle that nobody caught reaches the caller as a failure of a provider, once, with fixed text, however many providers it passed through.
	/// </summary>
	[Fact]
	public async Task GetAsync_CycleThatPassesThroughTwoProviders_ReachesTheCallerAsOneProviderFailure()
	{
		// Arrange
		_ = Provider<PlainFacility>(async (context, token) => await context.GetCapabilityAsync<OtherFacility>(token) is null ? null : new PlainFacility());
		_ = Provider<OtherFacility>(async (context, token) => await context.GetCapabilityAsync<PlainFacility>(token) is null ? null : new OtherFacility());
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct).AsTask().WaitAsync(_guard, Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.Equal(["provider:InvalidOperationException"], _events.Events);
	}

	/// <summary>
	/// Verifies that the lease keeps working after a cycle was found: the facility that did not take part can still be resolved.
	/// </summary>
	[Fact]
	public async Task GetAsync_AfterACycle_OtherFacilitiesStillResolve()
	{
		// Arrange
		_ = Provider<PlainFacility>(async (context, token) => await context.GetCapabilityAsync<PlainFacility>(token));
		OtherFacility other = new();
		_ = Provider<OtherFacility>((_, _) => Answer(other));
		await using LeaseCapabilities lease = NewLease();
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct).AsTask().WaitAsync(_guard, Ct));

		// Act
		OtherFacility? facility = await lease.GetAsync<OtherFacility>(Ct);

		// Assert
		Assert.Same(other, facility);
	}

	#endregion

	#region Failures

	/// <summary>
	/// Verifies that a provider that throws is reported with fixed text, that nothing the provider wrote reaches the exception or its inner exception, and that the failure is unclassified.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenAProviderThrows_ReportsFixedText_WithoutWhatTheProviderWrote()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new InvalidOperationException("password=hunter2 from the device"));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal("A capability provider failed while it was asked for a facility of the device lease.", failure.Message);
		Assert.Equal(NetTillerFailureKind.Unknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
		Assert.NotNull(failure.InnerException);
		Assert.Contains("InvalidOperationException", failure.InnerException.Message, StringComparison.Ordinal);
		Assert.Equal(["provider:InvalidOperationException"], _events.Events);
	}

	/// <summary>
	/// Verifies that a provider that fails with a classified failure passes the classification on, and still hides the text of that failure when it is not one of NetTiller's own types.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenAProviderThrowsAClassifiedFailure_KeepsTheClassification_AndTheFixedText()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new DeviceBusyException("device 10.1.1.1 is busy"));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, failure.FailureKind);
		Assert.True(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a provider that fails asynchronously, after an await, is reported the same way.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenAProviderThrowsAfterAnAwait_ReportsFixedText()
	{
		// Arrange
		_ = Provider<PlainFacility>(static async (_, _) =>
		{
			await Task.Yield();
			throw new IOException("secret text of the peer");
		});
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.DoesNotContain("secret text", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a container that cannot create a provider is a failure of the provider too.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheProvidersCannotBeListed_ReportsFixedText()
	{
		// Arrange
		_registry.ListingFails = new InvalidOperationException("Unable to resolve service for type 'Secret'");
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.DoesNotContain("Secret", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure is not kept: the next request asks the provider again.
	/// </summary>
	[Fact]
	public async Task GetAsync_AfterAFailure_AsksAgain()
	{
		// Arrange
		int attempt = 0;
		PlainFacility facility = new();
		DelegateProvider<PlainFacility> provider = Provider<PlainFacility>((_, _) => ++attempt == 1 ? throw new InvalidOperationException("first") : Answer(facility));
		await using LeaseCapabilities lease = NewLease();
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Act
		PlainFacility? second = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Same(facility, second);
		Assert.Equal(2, provider.Calls);
	}

	/// <summary>
	/// Verifies that a first provider that fails stops the resolution: a later provider is not asked, because the failure is not an answer.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheFirstProviderThrows_TheNextIsNotAsked()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new InvalidOperationException("no"));
		DelegateProvider<PlainFacility> next = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		await using LeaseCapabilities lease = NewLease();

		// Act
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(0, next.Calls);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller passes through unchanged, is not reported as a failure of the provider, and is not kept.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheCallerCancels_PassesTheCancellationThrough_AndAsksAgainLater()
	{
		// Arrange
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int attempt = 0;
		PlainFacility facility = new();
		_ = Provider<PlainFacility>(async (_, token) =>
		{
			if (++attempt == 1)
			{
				started.TrySetResult();
				await Task.Delay(Timeout.Infinite, token);
			}

			return facility;
		});
		await using LeaseCapabilities lease = NewLease();
		using CancellationTokenSource cancel = new();

		// Act
		Task<PlainFacility?> cancelled = lease.GetAsync<PlainFacility>(cancel.Token).AsTask();
		await started.Task.WaitAsync(_guard, Ct);
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cancelled.WaitAsync(_guard, Ct));
		PlainFacility? later = await lease.GetAsync<PlainFacility>(Ct).AsTask().WaitAsync(_guard, Ct);

		// Assert
		Assert.Same(facility, later);
		Assert.Empty(_events.Events);
	}

	/// <summary>
	/// Verifies that a cancellation the provider raises on its own, not caused by the token of the request, is a failure of the provider.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheProviderCancelsItself_IsAFailureOfTheProvider()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new OperationCanceledException("provider timeout"));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that a token that is already cancelled stops the request before a provider is asked.
	/// </summary>
	[Fact]
	public async Task GetAsync_WithACancelledToken_DoesNotAskTheProviders()
	{
		// Arrange
		DelegateProvider<PlainFacility> provider = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		await using LeaseCapabilities lease = NewLease();
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await lease.GetAsync<PlainFacility>(cancel.Token));

		// Assert
		Assert.Equal(0, provider.Calls);
	}

	#endregion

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

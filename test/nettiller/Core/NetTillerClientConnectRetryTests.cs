// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the repeat of a failed connect in a <see cref="NetTillerClient"/>, with a test policy that answers the questions of the loop: only a transient failure of the connection is repeated, the device slot is held during
/// the waits, a cancellation ends a wait at once, a plain client makes one attempt, and the client hands the observer of the policy what it needs to record each repeat. The client emits no retry telemetry of its own: the
/// package that brings a policy records the repeats, and its tests prove the records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientConnectRetryTests
{
	private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(100);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"retry-{Guid.NewGuid():N}.example.test";

	/// <summary>
	/// Verifies that a transient connect failure is repeated and the call then succeeds on the same device slot, taken once.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterTransientConnectFailures_ConnectsAgainAndSucceeds()
	{
		// Arrange
		using ClientRig rig = new(connectRetry: TestConnectRetryPolicy.Backoff(3));
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 2);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a timed-out connection is as transient as a refused one.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterAConnectTimeout_ConnectsAgain()
	{
		// Arrange
		using ClientRig rig = new(connectRetry: TestConnectRetryPolicy.Backoff(2));
		rig.Transports.FailNext(new DeviceConnectTimeoutException("timed out"));

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
	}

	/// <summary>
	/// Verifies that with the default options a failed connect is not repeated: one request, the failure as it is, and no repeat counted.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTheDefaultOptions_DoesNotRepeatAFailedConnect()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.FailNext(new DeviceConnectionException("refused"));

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.Single(rig.Transports.Requests);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.Equal(0, rig.Time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a failure that is not transient is never repeated, whatever the number of attempts: a rejected login (it can lock the account), a rejected host key, and an unsupported request.
	/// </summary>
	/// <param name="failureType">The kind of failure.</param>
	[Theory]
	[InlineData("auth")]
	[InlineData("host-key")]
	[InlineData("unsupported")]
	public async Task SendCommandAsync_AfterAFailureThatIsNotTransient_DoesNotRepeat(string failureType)
	{
		// Arrange
		using ClientRig rig = new(connectRetry: TestConnectRetryPolicy.Backoff(3));
		NetTillerException failure = failureType switch
		{
			"auth" => new DeviceAuthenticationException("denied"),
			"host-key" => new DeviceHostKeyException("changed"),
			_ => new DeviceUnsupportedException("not here"),
		};
		rig.Transports.FailNext(failure, times: 3);

		// Act
		NetTillerException thrown = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Single(rig.Transports.Requests);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that when every attempt fails the failure of the last one is thrown as it is, the slot is released once, the call counts as one failed connect, and the observer of the policy hears of the two repeats.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenEveryAttemptFails_ThrowsTheLastFailure_AndReleasesTheSlot()
	{
		// Arrange
		RecordingConnectRetryObserver observer = new();
		using ClientRig rig = new(connectRetry: new TestConnectRetryPolicy(3, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer });
		DeviceConnectionException failure = new("refused");
		rig.Transports.FailNext(failure, times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
		Assert.Equal(2, observer.Retries.Count);
	}

	/// <summary>
	/// Verifies that the client tells the observer of the policy about each repeat before the wait, with the number of the attempt that failed, the most attempts, the wait and the failure itself, and that it records
	/// nothing of its own: the retry counter stays empty, because only a policy that reports its repeats counts them.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_TellsTheObserverOfEachRepeat_AndCountsNothingItself()
	{
		// Arrange
		RecordingConnectRetryObserver observer = new();
		TestConnectRetryPolicy policy = new(3, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer };
		using ClientRig rig = new(connectRetry: policy);
		DeviceConnectionException refused = new("refused");
		rig.Transports.FailNext(refused, times: 2);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		_ = await call;

		// Assert
		Assert.Equal(
			[(1, 3, TimeSpan.FromMilliseconds(100), refused), (2, 3, TimeSpan.FromMilliseconds(200), refused)],
			observer.Retries.Select(static retry => (retry.Attempt, retry.MaxAttempts, retry.Delay, retry.Failure)));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
	}

	/// <summary>
	/// Verifies that the client asks the policy for the observer once for the call, before the first attempt, and hands it what an observer needs to record a repeat: the telemetry of the client, the device type of the call,
	/// the connect span of the call, and the logger of the client; and that the span carries no retry event from the client.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AsksThePolicyForTheObserverOnce_WithTheTelemetryTheDeviceTypeTheConnectSpanAndTheLogger()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		EventLogger logger = new();
		TestConnectRetryPolicy policy = TestConnectRetryPolicy.Backoff(3);
		using ClientRig rig = new(connectRetry: policy, logger: logger);
		rig.Transports.FailNext(new DeviceConnectionException("refused by 10.9.8.7"), times: 2);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		_ = await call;

		// Assert
		ObserverRequest request = Assert.Single(policy.Requests);
		Activity connect = Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_CONNECT);
		Assert.Same(rig.Telemetry, request.Telemetry);
		Assert.Equal("linux", request.DeviceType);
		Assert.Same(connect, request.Span);
		Assert.Same(logger, request.Logger);
		Assert.DoesNotContain(connect.Events, static e => e.Name == NetTillerTelemetryNames.EVENT_CONNECT_RETRY);
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_SUCCESS, connect.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
	}

	/// <summary>
	/// Verifies that an observer that throws on every repeat does not fail the connect: the client still makes every attempt the policy allows, tells the observer of each repeat, and throws the failure of the last attempt
	/// as it is, because a telemetry hook must never replace the failure of a connect.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheObserverThrows_StillMakesEveryAttempt_AndThrowsTheConnectFailure()
	{
		// Arrange
		ThrowingConnectRetryObserver observer = new(new InvalidOperationException("the telemetry is down"));
		using ClientRig rig = new(connectRetry: new TestConnectRetryPolicy(3, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer });
		DeviceConnectionException failure = new("refused");
		rig.Transports.FailNext(failure, times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(2, observer.Calls);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that an observer that throws does not fail a call whose connect then succeeds: the call returns its result.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheObserverThrows_AndALaterAttemptConnects_Succeeds()
	{
		// Arrange
		ThrowingConnectRetryObserver observer = new(new InvalidOperationException("the telemetry is down"));
		using ClientRig rig = new(connectRetry: new TestConnectRetryPolicy(3, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer });
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 2);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(2, observer.Calls);
	}

	/// <summary>
	/// Verifies that a policy that throws when it is asked for the observer does not fail the connect either: the policy is asked once, and the client still makes every attempt and throws the failure of the last one as it is.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenThePolicyThrowsCreatingTheObserver_StillMakesEveryAttempt_AndThrowsTheConnectFailure()
	{
		// Arrange
		TestConnectRetryPolicy policy = TestConnectRetryPolicy.Backoff(3);
		policy.CreateObserverFailure = new InvalidOperationException("the hook is broken");
		using ClientRig rig = new(connectRetry: policy);
		DeviceConnectionException failure = new("refused");
		rig.Transports.FailNext(failure, times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(3, rig.Transports.Requests.Count);
		_ = Assert.Single(policy.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a cancellation thrown by the observer while the caller has not cancelled is a failure of the hook like any other: it is swallowed, the client still makes every attempt, and the failure of the last one is
	/// thrown as it is.
	/// </summary>
	/// <param name="taskCanceled"><see langword="true"/> for a <see cref="TaskCanceledException"/>, <see langword="false"/> for an <see cref="OperationCanceledException"/>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheObserverThrowsACancellationAndTheCallerHasNotCancelled_StillMakesEveryAttempt_AndThrowsTheConnectFailure(bool taskCanceled)
	{
		// Arrange
		Exception hook = taskCanceled ? new TaskCanceledException("the observer timed out") : new OperationCanceledException("the observer was cancelled");
		ThrowingConnectRetryObserver observer = new(hook);
		using ClientRig rig = new(connectRetry: new TestConnectRetryPolicy(3, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer });
		DeviceConnectionException failure = new("refused");
		rig.Transports.FailNext(failure, times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(2, observer.Calls);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that when the caller's token is cancelled while the observer runs, the cancellation the observer throws is the one that ends the call: the exception is the observer's own, after the first attempt, and the slot
	/// is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallerCancelsAsTheObserverThrowsACancellation_EndsTheCallWithThatCancellation()
	{
		// Arrange
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		OperationCanceledException hook = new("the observer was cancelled");
		ThrowingConnectRetryObserver observer = new(hook, cancel.Cancel);
		using ClientRig rig = new(connectRetry: new TestConnectRetryPolicy(3, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer });
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: cancel.Token);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

		// Assert
		Assert.Same(hook, thrown);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(1, observer.Calls);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a cancellation thrown by the policy when it is asked for the observer, while the caller has not cancelled, does not fail the connect: the policy is asked once, the client still makes every attempt, and the
	/// failure of the last one is thrown as it is.
	/// </summary>
	/// <param name="taskCanceled"><see langword="true"/> for a <see cref="TaskCanceledException"/>, <see langword="false"/> for an <see cref="OperationCanceledException"/>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenThePolicyThrowsACancellationCreatingTheObserverAndTheCallerHasNotCancelled_StillMakesEveryAttempt_AndThrowsTheConnectFailure(bool taskCanceled)
	{
		// Arrange
		TestConnectRetryPolicy policy = TestConnectRetryPolicy.Backoff(3);
		policy.CreateObserverFailure = taskCanceled ? new TaskCanceledException("the hook timed out") : new OperationCanceledException("the hook was cancelled");
		using ClientRig rig = new(connectRetry: policy);
		DeviceConnectionException failure = new("refused");
		rig.Transports.FailNext(failure, times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(3, rig.Transports.Requests.Count);
		_ = Assert.Single(policy.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that when the caller's token is cancelled while the policy creates the observer, the cancellation the hook throws is the one that ends the call, before any attempt is made, and the slot is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallerCancelsAsThePolicyThrowsACancellationCreatingTheObserver_EndsTheCallWithThatCancellationBeforeAnyAttempt()
	{
		// Arrange
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		OperationCanceledException hook = new("the hook was cancelled");
		TestConnectRetryPolicy policy = TestConnectRetryPolicy.Backoff(3);
		policy.CreateObserverFailure = hook;
		policy.BeforeCreateObserverFailure = cancel.Cancel;
		using ClientRig rig = new(connectRetry: policy);

		// Act
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: cancel.Token));

		// Assert
		Assert.Same(hook, thrown);
		Assert.Empty(rig.Transports.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that only a cancellation escapes the guard of the hook: when the caller's token is cancelled while the policy creates the observer and the hook throws another failure, that failure is swallowed, so the call
	/// does not end with it (it ends with what the connect gives for a cancelled token: the cancellation of the caller or the connect failure), and the slot is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallerCancelsAsThePolicyThrowsAnotherFailureCreatingTheObserver_DoesNotEndTheCallWithThatFailure()
	{
		// Arrange
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		InvalidOperationException hook = new("the hook is broken");
		TestConnectRetryPolicy policy = TestConnectRetryPolicy.Backoff(3);
		policy.CreateObserverFailure = hook;
		policy.BeforeCreateObserverFailure = cancel.Cancel;
		using ClientRig rig = new(connectRetry: policy);
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 3);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: cancel.Token);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		Exception? thrown = await Record.ExceptionAsync(() => call);

		// Assert
		Assert.NotNull(thrown);
		Assert.NotSame(hook, thrown);
		Assert.IsNotType<InvalidOperationException>(thrown);
		Assert.True(thrown is OperationCanceledException or DeviceConnectionException, $"The call ended with {thrown.GetType().Name}.");
		_ = Assert.Single(policy.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a policy that returns no observer (the default of the interface) still gets its repeats: the connect is repeated as the policy decides, and nothing is recorded.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAPolicyThatReturnsNoObserver_StillRepeatsTheConnect()
	{
		// Arrange
		TestConnectRetryPolicy policy = TestConnectRetryPolicy.Backoff(2);
		using ClientRig rig = new(connectRetry: policy);
		rig.Transports.FailNext(new DeviceConnectionException("refused"));

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Single(policy.Requests);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that a policy of one attempt is never asked for an observer: the connect is a plain call and no observer is created for it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAPolicyOfOneAttempt_NeverAsksForAnObserver()
	{
		// Arrange
		TestConnectRetryPolicy policy = new(1, TimeSpan.Zero, TimeSpan.Zero) { Observer = new RecordingConnectRetryObserver() };
		using ClientRig rig = new(connectRetry: policy);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Empty(policy.Requests);
	}

	/// <summary>
	/// Verifies that a probe repeats its connect too, and that the observer is asked for without a span of its own: the probe is a connect as a whole, so the connect span is the current activity that the observer then finds.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_AfterATransientConnectFailure_ConnectsAgain_AndAsksForTheObserverWithoutASpanOfItsOwn()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		RecordingConnectRetryObserver observer = new();
		TestConnectRetryPolicy policy = new(2, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1)) { Observer = observer };
		using ClientRig rig = new(connectRetry: policy);
		rig.Transports.FailNext(new DeviceConnectionException("refused"));

		// Act
		Task<DeviceProbeResult> probe = rig.Client.TestConnectionAsync(new DeviceTarget(host), Ct);
		await rig.Time.AdvanceUntilCompletedAsync(probe, _step);
		DeviceProbeResult result = await probe;

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Activity connect = Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_CONNECT);
		ObserverRequest request = Assert.Single(policy.Requests);
		Assert.Null(request.Span);
		Assert.Same(connect, request.Current);
		_ = Assert.Single(observer.Retries);
	}

	/// <summary>
	/// Verifies that the device slot stays held during the wait between two attempts: another call to the same device finds it busy instead of queueing behind the repeat.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_DuringTheWaitBetweenAttempts_HoldsTheDeviceSlot()
	{
		// Arrange
		using ClientRig rig = new(connectRetry: TestConnectRetryPolicy.Backoff(2));
		rig.Transports.FailNext(new DeviceConnectionException("refused"));
		Task<CommandResult> first = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await WaitForTheWaitAsync(rig.Time);

		// Act
		await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));
		await rig.Time.AdvanceUntilCompletedAsync(first, _step);
		CommandResult result = await first;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
	}

	/// <summary>
	/// Verifies that a cancellation ends the wait between two attempts at once, without the clock moving, throws the cancellation, and releases the slot.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledDuringTheWait_EndsAtOnce_AndReleasesTheSlot()
	{
		// Arrange
		using ClientRig rig = new(connectRetry: new TestConnectRetryPolicy(3, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)));
		rig.Transports.FailNext(new DeviceConnectionException("refused"), times: 3);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> call = rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: cancel.Token);
		await WaitForTheWaitAsync(rig.Time);

		// Act
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

		// Assert
		Assert.Equal(TimeSpan.Zero, rig.Time.Elapsed);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(0, rig.Time.LiveTimerCount);
	}

	/// <summary>Lets the call run until it waits on the clock between two attempts, so the test acts during the wait.</summary>
	private static async Task WaitForTheWaitAsync(ManualTimeProvider time)
	{
		for (int spin = 0; spin < 100_000 && time.LiveTimerCount == 0; spin++)
		{
			await Task.Yield();
		}

		Assert.True(time.LiveTimerCount > 0, "The call never waited between two attempts.");
	}

	/// <summary>
	/// Verifies that a client built with <c>AddNetTiller</c> alone makes exactly one attempt when the connect fails with a transient failure: the core ships no policy that repeats a connect, so the failure is thrown as it is and
	/// no wait is armed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAPlainContainer_MakesExactlyOneAttemptOnATransientConnectFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		FlakyConnects sessions = new(farm.Factory, failures: 2);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddSingleton<IDeviceSessionFactory>(sessions);
		_ = services.AddNetTillerWithDefaultDrivers(static options => Domain(options)).UseSshLikeProtocol();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.Equal(1, sessions.Attempts);
		Assert.Equal(0, time.Elapsed.Ticks);
		Assert.Equal(1, provider.GetRequiredService<IConnectRetryPolicy>().MaxAttempts);
	}

	/// <summary>
	/// Verifies that the <c>NetTiller:ConnectRetry*</c> configuration keys are a silent no-op: binding them neither fails nor changes the behavior, so a client built from a configuration that carries them makes one attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithTheRetiredRetryKeysInConfiguration_StillMakesExactlyOneAttempt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		FlakyConnects sessions = new(farm.Factory, failures: 2);
		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["NetTiller:DeviceType"] = "linux",
			["NetTiller:Username"] = "netops",
			["NetTiller:Password"] = TestSessions.PASSWORD,
			["NetTiller:ConnectRetryMaxAttempts"] = "3",
			["NetTiller:ConnectRetryInitialDelay"] = "00:00:00.100",
			["NetTiller:ConnectRetryMaxDelay"] = "00:00:01",
			["NetTiller:ConnectRetryJitterPercent"] = "0",
		};
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddSingleton<IDeviceSessionFactory>(sessions);
		_ = services.AddNetTillerWithDefaultDrivers("NetTiller").UseSshLikeProtocol();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		await time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.Equal(1, sessions.Attempts);
		Assert.Equal(1, provider.GetRequiredService<IConnectRetryPolicy>().MaxAttempts);
	}

	/// <summary>
	/// Verifies that the public emit seam of the telemetry counts one repeat in the retry counter with the bounded device type and the outcome of the failure as the only tags, and in the health counters behind the snapshot.
	/// </summary>
	[Fact]
	public void ConnectRetried_CountsOneRepeat_WithBoundedTags_AndFeedsTheHealthCounters()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		rig.Telemetry.ConnectRetried("Router 10.0.0.1", new DeviceConnectTimeoutException("slow"));

		// Assert
		ObservedMeasurement measurement = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.Equal(1, measurement.Value);
		Assert.Equal(["device.type", "outcome"], measurement.Tags.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("other", measurement.Tags["device.type"]);
		Assert.Equal("connect_timeout", measurement.Tags["outcome"]);
		Assert.Equal(1, rig.Telemetry.HealthCounters.ConnectRetries);
	}

	/// <summary>
	/// Verifies that the emit seam refuses a missing failure.
	/// </summary>
	[Fact]
	public void ConnectRetried_WithAMissingFailure_Throws()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => rig.Telemetry.ConnectRetried("linux", null!));

		// Assert
		Assert.Equal("failure", failure.ParamName);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that the bounded error type of a failure kind is the value of the closed set that the kind maps to, and the fallback for a kind this version does not know.
	/// </summary>
	/// <param name="kind">The failure kind.</param>
	/// <param name="expected">The <c>error.type</c> value.</param>
	[Theory]
	[InlineData(NetTillerFailureKind.ConnectFailed, "connect_failed")]
	[InlineData(NetTillerFailureKind.ConnectTimeout, "connect_timeout")]
	[InlineData(NetTillerFailureKind.AuthenticationFailed, "authentication_failed")]
	[InlineData((NetTillerFailureKind)9999, "_OTHER")]
	public void BoundErrorType_MapsAFailureKindToTheValueOfItsSet(NetTillerFailureKind kind, string expected) =>
		Assert.Equal(expected, NetTillerTelemetry.BoundErrorType(kind));

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
	}

	// A session factory whose first connects fail with a transient failure of the connection and which then hands the connect to the factory of the scripted devices.
	private sealed class FlakyConnects(IDeviceSessionFactory inner, int failures) : IDeviceSessionFactory
	{
		private int _remaining = failures;

		public int Attempts { get; private set; }

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Attempts++;
			if (_remaining > 0)
			{
				_remaining--;
				throw new DeviceConnectionException("refused");
			}

			return inner.ConnectAsync(options, cancellationToken);
		}
	}
}

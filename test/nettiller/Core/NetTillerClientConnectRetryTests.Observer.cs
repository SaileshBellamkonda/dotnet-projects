// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientConnectRetryTests
{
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
}

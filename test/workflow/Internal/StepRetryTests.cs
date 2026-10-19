// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Behavior coverage for <see cref="StepRetry"/> and <see cref="StepRetryPolicy"/>.
/// </summary>
/// <remarks>
/// The delay arithmetic is proven as a pure function, separately from the loop that consumes it — the same split
/// <c>LockRenewalLoopTests</c> uses, and for the same reason: the interesting cases (overflow, expiry, a
/// predicate that throws) are all arithmetic, and driving them through a scripted workflow would prove the
/// scripting rather than the formula.
/// <para>
/// <see cref="RecordingRunContext"/> advances its clock to each timer's fire time, because that is what the real
/// engine does: a durable timer's completion is what moves the workflow's logical time forward. Without that,
/// <see cref="StepRetryPolicy.RetryTimeout"/> could never elapse and half of these tests would pass vacuously.
/// </para>
/// </remarks>
public sealed class StepRetryTests
{
	private static readonly DateTime _origin = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallThatSucceedsFirstTime_IsNotRetriedAndSchedulesNoTimer()
	{
		RecordingRunContext context = new();
		int calls = 0;

		string? result = await StepRetry.RunAsync(context, Policy(attempts: 3), () =>
		{
			calls++;
			return Task.FromResult("ok");
		}, TestContext.Current.CancellationToken);

		Assert.Equal("ok", result);
		Assert.Equal(1, calls);
		Assert.Empty(context.Timers);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallThatFailsThenSucceeds_IsRetriedBehindOneTimer()
	{
		RecordingRunContext context = new();
		int calls = 0;

		string? result = await StepRetry.RunAsync(context, Policy(attempts: 3), () =>
		{
			calls++;
			return calls == 1 ? Task.FromException<string>(new InvalidOperationException("transient")) : Task.FromResult("ok");
		}, TestContext.Current.CancellationToken);

		Assert.Equal("ok", result);
		Assert.Equal(2, calls);
		Assert.Single(context.Timers);
		Assert.Equal(_origin.AddSeconds(10), context.Timers[0]);
	}

	/// <summary>
	/// Exhausting the policy rethrows the <em>last</em> failure, preserving its type — a caller catching a
	/// specific exception must still see it after the retries, not a wrapper.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExhaustingEveryAttempt_RethrowsTheLastFailureUnwrapped()
	{
		RecordingRunContext context = new();
		int calls = 0;

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 3), () =>
			{
				calls++;
				return Task.FromException<string>(new InvalidOperationException($"failure {calls}"));
			}, TestContext.Current.CancellationToken));

		Assert.Equal("failure 3", thrown.Message);
		Assert.Equal(3, calls);
	}

	/// <summary>
	/// Pins the deliberate behaviour that no trailing timer is scheduled once the attempts are spent.
	/// </summary>
	/// <remarks>
	/// An exhausted chain of N attempts writes exactly N-1 timers, not N. Asserting the count is the only way
	/// that stays true: a trailing timer would fire immediately, so nothing about the retry's observable timing
	/// would reveal it.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExhaustingEveryAttempt_SchedulesOneTimerFewerThanAttempts()
	{
		RecordingRunContext context = new();

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 4), () => Task.FromException<string>(new InvalidOperationException("nope")), TestContext.Current.CancellationToken));

		Assert.Equal(3, context.Timers.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASinglePermittedAttempt_RunsOnceAndSchedulesNoTimer()
	{
		RecordingRunContext context = new();
		int calls = 0;

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 1), () =>
			{
				calls++;
				return Task.FromException<string>(new InvalidOperationException("nope"));
			}, TestContext.Current.CancellationToken));

		Assert.Equal(1, calls);
		Assert.Empty(context.Timers);
	}

	/// <summary>
	/// A failure the step itself declared non-retriable ends the chain immediately.
	/// </summary>
	/// <remarks>
	/// Without this the policy would keep retrying something the step has already said cannot succeed — burning
	/// the whole attempt budget, and the durable timers between them, on a guaranteed failure.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFailureMarkedNonRetriable_StopsImmediatelyWithoutATimer()
	{
		RecordingRunContext context = new();
		int calls = 0;
		StepFailedException failure = new(
			scheduleId: 7,
			name: "Doomed",
			version: "V1",
			reason: "will never work",
			failureDetails: new FailureDetails("Type", "will never work", stackTrace: null, innerFailure: null, isNonRetriable: true));

		StepFailedException thrown = await Assert.ThrowsAsync<StepFailedException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 5), () =>
			{
				calls++;
				return Task.FromException<string>(failure);
			}, TestContext.Current.CancellationToken));

		Assert.Same(failure, thrown);
		Assert.Equal(1, calls);
		Assert.Empty(context.Timers);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFailureMarkedRetriable_IsStillRetried()
	{
		RecordingRunContext context = new();
		int calls = 0;
		StepFailedException failure = new(
			scheduleId: 7,
			name: "Flaky",
			version: "V1",
			reason: "try again",
			failureDetails: new FailureDetails("Type", "try again", stackTrace: null, innerFailure: null, isNonRetriable: false));

		await Assert.ThrowsAsync<StepFailedException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 3), () =>
			{
				calls++;
				return Task.FromException<string>(failure);
			}, TestContext.Current.CancellationToken));

		Assert.Equal(3, calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APredicateThatDeclinesTheFailure_StopsWithoutATimer()
	{
		RecordingRunContext context = new();
		int calls = 0;
		StepRetryPolicy policy = new(TimeSpan.FromSeconds(10), maxAttempts: 5) { ShouldRetry = exception => exception is not InvalidOperationException };

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, policy, () =>
			{
				calls++;
				return Task.FromException<string>(new InvalidOperationException("declined"));
			}, TestContext.Current.CancellationToken));

		Assert.Equal(1, calls);
		Assert.Empty(context.Timers);
	}

	/// <summary>
	/// Timer fire times follow <c>first * coefficient^attempt</c>, each one relative to the clock as it stood
	/// when that attempt failed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ABackoffCoefficient_CompoundsTheDelayAcrossAttempts()
	{
		RecordingRunContext context = new();
		StepRetryPolicy policy = new(TimeSpan.FromSeconds(1), maxAttempts: 4) { BackoffCoefficient = 2 };

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, policy, () => Task.FromException<string>(new InvalidOperationException("nope")), TestContext.Current.CancellationToken));

		// 1s, then 2s, then 4s — each measured from the clock the previous timer advanced to.
		Assert.Equal(
			[_origin.AddSeconds(1), _origin.AddSeconds(3), _origin.AddSeconds(7)],
			context.Timers);
	}

	[Theory]
	[InlineData(0, 1000)]
	[InlineData(1, 2000)]
	[InlineData(2, 4000)]
	[InlineData(3, 5000)] // 8000 would exceed MaxRetryInterval, so the cap applies.
	[InlineData(9, 5000)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeNextDelay_CompoundsThenSaturatesAtTheMaximum(int attempt, int expectedMilliseconds)
	{
		StepRetryPolicy policy = new(TimeSpan.FromSeconds(1), maxAttempts: 20)
		{
			BackoffCoefficient = 2,
			MaxRetryInterval = TimeSpan.FromSeconds(5),
		};

		TimeSpan delay = StepRetry.ComputeNextDelay(policy, attempt, _origin, _origin, new InvalidOperationException());

		Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), delay);
	}

	/// <summary>
	/// A coefficient large enough to overflow a <see cref="TimeSpan"/> must saturate, never throw.
	/// </summary>
	/// <remarks>
	/// Computing the delay in <see cref="double"/> milliseconds and only comparing it against the
	/// maximum would, with the default uncapped <see cref="StepRetryPolicy.MaxRetryInterval"/>, let a compounded delay
	/// reach infinity so that the subsequent <c>DateTime.Add</c> throws — turning a retry policy into a crash
	/// inside the workflow body. Saturating here means the workflow gets a very distant timer instead, which is
	/// a policy the caller configured rather than a fault.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeNextDelay_WithAnOverflowingBackoff_SaturatesInsteadOfThrowing()
	{
		StepRetryPolicy policy = new(TimeSpan.FromDays(1), maxAttempts: 100) { BackoffCoefficient = 1000 };

		TimeSpan delay = StepRetry.ComputeNextDelay(policy, attempt: 99, _origin, _origin, new InvalidOperationException());

		Assert.Equal(TimeSpan.MaxValue, delay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeNextDelay_PastTheRetryTimeout_ReturnsZero()
	{
		StepRetryPolicy policy = new(TimeSpan.FromSeconds(1), maxAttempts: 20) { RetryTimeout = TimeSpan.FromMinutes(1) };

		Assert.Equal(TimeSpan.Zero, StepRetry.ComputeNextDelay(policy, attempt: 0, _origin, _origin.AddMinutes(2), new InvalidOperationException()));
		Assert.NotEqual(TimeSpan.Zero, StepRetry.ComputeNextDelay(policy, attempt: 0, _origin, _origin.AddSeconds(30), new InvalidOperationException()));
	}

	/// <summary>
	/// A <see cref="StepRetryPolicy.ShouldRetry"/> predicate that throws must not replace the failure the caller
	/// is actually retrying.
	/// </summary>
	/// <remarks>
	/// Swallowing here is deliberate: the predicate is caller-supplied code running
	/// inside the workflow body, and letting its fault escape would report the wrong exception entirely — the
	/// original step failure would be lost and a caller would debug their predicate instead of their step.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APredicateThatThrows_DoesNotMaskTheOriginalFailure()
	{
		RecordingRunContext context = new();
		StepRetryPolicy policy = new(TimeSpan.FromSeconds(1), maxAttempts: 3) { ShouldRetry = _ => throw new NotSupportedException("predicate is broken") };

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, policy, () => Task.FromException<string>(new InvalidOperationException("the real failure")), TestContext.Current.CancellationToken));

		Assert.Equal("the real failure", thrown.Message);
		Assert.Empty(context.Timers);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APolicyWithNoAttempts_IsRejectedAtConstruction()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new StepRetryPolicy(TimeSpan.FromSeconds(1), maxAttempts: 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new StepRetryPolicy(TimeSpan.FromSeconds(-1), maxAttempts: 1));
	}

	/// <summary>A deadline that has already elapsed before the chain even starts must not spend a single attempt.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeadlineTokenAlreadyCanceled_StopsBeforeTheFirstAttempt()
	{
		RecordingRunContext context = new();
		using CancellationTokenSource deadline = new();
		await deadline.CancelAsync();
		int calls = 0;

		OperationCanceledException thrown = await Assert.ThrowsAsync<OperationCanceledException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 3), () =>
			{
				calls++;
				return Task.FromResult("unreached");
			}, deadline.Token));

		Assert.Equal(deadline.Token, thrown.CancellationToken);
		Assert.Equal(0, calls);
		Assert.Empty(context.Timers);
	}

	/// <summary>
	/// A deadline that fires while an attempt is in flight — surfacing as that attempt's own
	/// <see cref="OperationCanceledException"/> bound to the deadline token — ends the chain immediately rather
	/// than spending the rest of the policy's budget (and durable timers) on attempts a deadline has already
	/// doomed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeadlineTokenCanceledDuringAnAttempt_StopsRetryingImmediately()
	{
		RecordingRunContext context = new();
		using CancellationTokenSource deadline = new();
		int calls = 0;

		TaskCanceledException thrown = await Assert.ThrowsAsync<TaskCanceledException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 5), async () =>
			{
				// Simulates the deadline firing while this attempt was in flight: the token was still live when
				// the top-of-loop check passed, and only becomes canceled as part of this attempt's own failure --
				// exactly as ScheduleStep's AbandonToken registration would resolve it mid-attempt for real.
				calls++;
				await deadline.CancelAsync().ConfigureAwait(true);
				return await Task.FromCanceled<string>(deadline.Token).ConfigureAwait(true);
			}, deadline.Token));

		Assert.Equal(deadline.Token, thrown.CancellationToken);
		Assert.Equal(1, calls);
		Assert.Empty(context.Timers);
	}

	/// <summary>A deadline token that never fires must not change ordinary retry behavior in any way.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALiveDeadlineTokenThatNeverFires_StillRetriesNormally()
	{
		RecordingRunContext context = new();
		using CancellationTokenSource deadline = new();
		int calls = 0;

		string? result = await StepRetry.RunAsync(context, Policy(attempts: 3), () =>
		{
			calls++;
			return calls == 1 ? Task.FromException<string>(new InvalidOperationException("transient")) : Task.FromResult("ok");
		}, deadline.Token);

		Assert.Equal("ok", result);
		Assert.Equal(2, calls);
		Assert.Single(context.Timers);
	}

	/// <summary>The backoff wait between attempts is itself interruptible by the same deadline token.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeadlineToken_IsForwardedOntoTheBackoffTimer()
	{
		RecordingRunContext context = new();
		using CancellationTokenSource deadline = new();

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => StepRetry.RunAsync<string>(context, Policy(attempts: 2), () => Task.FromException<string>(new InvalidOperationException("nope")), deadline.Token));

		Assert.Single(context.TimerTokens);
		Assert.Equal(deadline.Token, context.TimerTokens[0]);
	}

	private static StepRetryPolicy Policy(int attempts) => new(TimeSpan.FromSeconds(10), attempts);

	/// <summary>
	/// A <see cref="WorkflowRunContext"/> that records the timers it is asked for and advances its own logical
	/// clock to each one's fire time, the way a real durable timer's completion does.
	/// </summary>
	private sealed class RecordingRunContext : WorkflowRunContext
	{
		private DateTime _now = _origin;

		public List<DateTime> Timers { get; } = [];

		public List<CancellationToken> TimerTokens { get; } = [];

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "instance-1", ExecutionId = "exec-1" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => _now;

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
			=> throw new NotSupportedException("This context exists to observe timers, not to schedule steps.");

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
			=> throw new NotSupportedException("This context exists to observe timers, not to schedule steps.");

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input)
			=> throw new NotSupportedException("This context exists to observe timers, not to create sub-workflows.");

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default)
		{
			Timers.Add(fireAt);
			TimerTokens.Add(cancellationToken);
			_now = fireAt;
			return Task.FromResult(state);
		}

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException("This context exists to observe timers, not to receive events.");

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null)
			=> throw new NotSupportedException("This context exists to observe timers, not to send events.");

		public override string GetVersion(string versionKey, string currentVersion)
			=> throw new NotSupportedException("This context exists to observe timers, not to version-branch.");

		public override void SetDeadline(DateTime deadline)
			=> throw new NotSupportedException("This context exists to observe timers, not to set a deadline.");

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false)
			=> throw new NotSupportedException("This context exists to observe timers, not to continue as new.");

		public override Guid NewGuid() => Guid.Empty;
	}
}

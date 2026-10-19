// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Behavior coverage for <see cref="RetryStepClientProxy"/>: retry-until-success, retry exhaustion, wrapping
/// a plain target as well as an <see cref="StepClientProxy"/>-created proxy (proxy-of-proxy layering), and
/// the non-<see cref="Task"/> error path.
/// </summary>
public sealed class RetryStepClientProxyTests
{
	private static readonly StepRetryPolicy _fastRetryPolicy = new(TimeSpan.FromMilliseconds(1), maxAttempts: 3);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FlakyAsync_ThatFailsTwiceThenSucceeds_RetriesUntilSuccess()
	{
		FlakyTarget target = new(failuresBeforeSuccess: 2);
		IRetryTestSteps client = RetryStepClientProxy.Create<IRetryTestSteps>(new RetryTestRunContext(), _fastRetryPolicy, target);

		string result = await client.FlakyAsync("payload");

		Assert.Equal("succeeded", result);
		Assert.Equal(3, target.CallCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AlwaysFailsAsync_ExceedingMaxAttempts_ThrowsTheUnderlyingExceptionUnwrapped()
	{
		FlakyTarget target = new(failuresBeforeSuccess: int.MaxValue);
		IRetryTestSteps client = RetryStepClientProxy.Create<IRetryTestSteps>(new RetryTestRunContext(), _fastRetryPolicy, target);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.AlwaysFailsAsync("payload"));

		Assert.Equal("always fails for 'payload'", ex.Message);
		Assert.Equal(_fastRetryPolicy.MaxAttempts, target.CallCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NotATaskMethod_ForANonTaskReturnType_ThrowsInvalidOperationException()
	{
		FlakyTarget target = new(failuresBeforeSuccess: 0);
		IRetryTestSteps client = RetryStepClientProxy.Create<IRetryTestSteps>(new RetryTestRunContext(), _fastRetryPolicy, target);

		Assert.Throws<InvalidOperationException>(() => client.NotATaskMethod("payload"));
	}

	/// <summary>
	/// Retrying a bare <see cref="Task"/>-returning method only works when the wrapped target is itself a
	/// scheduling proxy — its generic <c>ScheduleStep&lt;object&gt;</c> call always yields a real
	/// <see cref="Task{Object}"/> underneath, whatever the interface method's declared return type. That mirrors
	/// <see cref="WorkflowRunContextExtensions.CreateRetryableClient{T}"/>'s only supported
	/// composition (retry always wraps <see cref="StepClientProxy.Create{T}"/>'s output), never a
	/// hand-written plain-<see cref="Task"/> target.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FlakyVoidAsync_WrappingAStepClientProxy_RetriesThroughTheInnerSchedulingProxy()
	{
		SchedulingRunContext recording = new() { FailuresBeforeSuccess = 1, NextResult = null };
		IRetryTestSteps scheduleProxy = StepClientProxy.Create<IRetryTestSteps>(recording, null);
		IRetryTestSteps client = RetryStepClientProxy.Create<IRetryTestSteps>(recording, _fastRetryPolicy, scheduleProxy);

		await client.FlakyVoidAsync("payload");

		Assert.Equal(2, recording.ScheduleCallCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FlakyAsync_WrappingAStepClientProxy_RetriesThroughTheInnerSchedulingProxy()
	{
		SchedulingRunContext recording = new() { FailuresBeforeSuccess = 2, NextResult = "scheduled-after-retries" };
		IRetryTestSteps scheduleProxy = StepClientProxy.Create<IRetryTestSteps>(recording, null);
		IRetryTestSteps client = RetryStepClientProxy.Create<IRetryTestSteps>(recording, _fastRetryPolicy, scheduleProxy);

		string result = await client.FlakyAsync("payload");

		Assert.Equal("scheduled-after-retries", result);
		Assert.Equal(3, recording.ScheduleCallCount);
	}

	/// <summary>
	/// A step interface exercising every <see cref="RetryStepClientProxy"/> code path: <see cref="Task"/>
	/// and <see cref="Task{TResult}"/> retry, retry exhaustion, and the non-<see cref="Task"/> error path. Every
	/// <see cref="Task"/>-returning method carries an <see cref="StepAttribute"/> so the same interface also
	/// works when routed through <see cref="StepClientProxy"/>.
	/// </summary>
	internal interface IRetryTestSteps
	{
		[Step(Name = "Flaky", Version = "1.0")]
		Task<string> FlakyAsync(string input);

		[Step(Name = "FlakyVoid", Version = "1.0")]
		Task FlakyVoidAsync(string input);

		[Step(Name = "AlwaysFails", Version = "1.0")]
		Task<string> AlwaysFailsAsync(string input);

		string NotATaskMethod(string input);
	}

	/// <summary>
	/// An <see cref="IRetryTestSteps"/> implementation that fails a configurable number of times before
	/// succeeding, recording every call it receives. Failures are surfaced via <see cref="Task.FromException"/>
	/// rather than a synchronous <see langword="throw"/> — matching how a real <see langword="async"/> step fails
	/// (the exception lives in the returned <see cref="Task"/>'s fault state, not thrown directly by the call), so
	/// it is <see cref="StepRetry"/> that observes it and not a stray
	/// <see cref="System.Reflection.TargetInvocationException"/> from <see cref="MethodInfo.Invoke"/>.
	/// </summary>
	private sealed class FlakyTarget(int failuresBeforeSuccess) : IRetryTestSteps
	{
		private int _remainingFailures = failuresBeforeSuccess;

		public int CallCount { get; private set; }

		public Task<string> FlakyAsync(string input)
		{
			CallCount++;
			return _remainingFailures-- > 0
				? Task.FromException<string>(new InvalidOperationException($"flaky failure for '{input}'"))
				: Task.FromResult("succeeded");
		}

		public Task FlakyVoidAsync(string input) => throw new NotSupportedException("Retrying a bare-Task target directly is unsupported; see FlakyVoidAsync_WrappingAStepClientProxy_RetriesThroughTheInnerSchedulingProxy.");

		public Task<string> AlwaysFailsAsync(string input)
		{
			CallCount++;
			return Task.FromException<string>(new InvalidOperationException($"always fails for '{input}'"));
		}

		public string NotATaskMethod(string input) => input;
	}

	/// <summary>
	/// A <see cref="WorkflowRunContext"/> supplying the deterministic clock and immediately-completing timers
	/// <see cref="StepRetry"/> needs to run a retry chain — every other member throws.
	/// </summary>
	/// <remarks>
	/// The timers complete without advancing the clock, which is safe here only because no test in this file
	/// configures a <see cref="StepRetryPolicy.RetryTimeout"/>; the timing behaviour itself belongs to
	/// <see cref="StepRetryTests"/>, whose context does advance.
	/// </remarks>
	private class RetryTestRunContext : WorkflowRunContext
	{
		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "retry-test-instance", ExecutionId = "retry-test-execution" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime { get; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => Task.FromResult(state);

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => Guid.Empty;
	}

	/// <summary>
	/// A <see cref="RetryTestRunContext"/> that also schedules, failing the first
	/// <see cref="FailuresBeforeSuccess"/> attempts — the proxy-of-proxy tests need one context playing both
	/// roles, since retry and scheduling are layered over the same run context.
	/// </summary>
	private sealed class SchedulingRunContext : RetryTestRunContext
	{
		public int FailuresBeforeSuccess { get; set; }

		public object? NextResult { get; set; }

		public int ScheduleCallCount { get; private set; }

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
		{
			ScheduleCallCount++;
			return FailuresBeforeSuccess-- > 0
				? Task.FromException<TResult>(new InvalidOperationException($"scheduled failure for '{name}'"))
				: Task.FromResult((TResult)NextResult!);
		}
	}
}

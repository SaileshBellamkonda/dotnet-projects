// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Behavior coverage for <see cref="StepDeadlineProxy"/>: the call-wins and timer-wins sides of its race, the
/// non-<see cref="Task"/> error path, <see cref="IStepDeadlineTarget"/> forwarding through a wrapped
/// <see cref="RetryStepClientProxy"/>, and that each call gets its own abandon token.
/// </summary>
public sealed class StepDeadlineProxyTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_CompletingBeforeTheDeadline_ReturnsNormallyAndCancelsTheTimer()
	{
		DeadlineTestRunContext context = new();
		ITestSteps client = StepDeadlineProxy.Create(context, TimeSpan.FromMinutes(5), StepClientProxy.Create<ITestSteps>(context, null));

		Task<string> resultTask = client.DoWorkAsync("payload");

		Assert.False(resultTask.IsCompleted);
		(DateTime fireAt, CancellationToken timerToken) = Assert.Single(context.TimerRequests);
		Assert.Equal(context.CurrentUtcDateTime.AddMinutes(5), fireAt);
		Assert.False(timerToken.IsCancellationRequested);

		context.CompleteSchedule(0, "scheduled-result");

		Assert.Equal("scheduled-result", await resultTask.ConfigureAwait(true));
		Assert.True(context.TimerRequests[0].Token.IsCancellationRequested);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_DeadlineFiringFirst_ThrowsStepDeadlineExceededException()
	{
		DeadlineTestRunContext context = new();
		ITestSteps client = StepDeadlineProxy.Create(context, TimeSpan.FromMinutes(5), StepClientProxy.Create<ITestSteps>(context, null));

		Task<string> resultTask = client.DoWorkAsync("payload");
		(_, _, StepScheduleOptions? options, _) = Assert.Single(context.ScheduleCalls);
		Assert.NotNull(options);
		Assert.True(options!.AbandonToken.HasValue);
		Assert.False(options.AbandonToken!.Value.IsCancellationRequested);

		context.FireTimer(0);

		StepDeadlineExceededException thrown = await Assert.ThrowsAsync<StepDeadlineExceededException>(() => resultTask);
		Assert.IsAssignableFrom<OperationCanceledException>(thrown.InnerException);
		Assert.True(options.AbandonToken.Value.IsCancellationRequested);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoVoidWorkAsync_ForABareTaskMethod_CompletesNormallyBeforeTheDeadline()
	{
		DeadlineTestRunContext context = new();
		ITestSteps client = StepDeadlineProxy.Create(context, TimeSpan.FromMinutes(5), StepClientProxy.Create<ITestSteps>(context, null));

		Task voidTask = client.DoVoidWorkAsync("payload");
		context.CompleteSchedule(0, null);
		await voidTask.ConfigureAwait(true);

		Assert.Single(context.ScheduleCalls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NotATaskMethod_ForANonTaskReturnType_ThrowsInvalidOperationException()
	{
		DeadlineTestRunContext context = new();
		ITestSteps client = StepDeadlineProxy.Create(context, TimeSpan.FromMinutes(5), StepClientProxy.Create<ITestSteps>(context, null));

		Assert.Throws<InvalidOperationException>(() => client.NotATaskMethod("payload"));
	}

	/// <summary>
	/// The abandon token must reach the innermost <see cref="StepClientProxy"/> even with a
	/// <see cref="RetryStepClientProxy"/> layered in between, since <see cref="StepCallOptions.TotalTimeout"/>
	/// spans every attempt a retry policy would otherwise make.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_WrappingARetryStepClientProxy_ForwardsTheAbandonTokenToTheInnerStepClientProxy()
	{
		DeadlineTestRunContext context = new();
		ITestSteps scheduleProxy = StepClientProxy.Create<ITestSteps>(context, null);
		ITestSteps retryProxy = RetryStepClientProxy.Create(context, new StepRetryPolicy(TimeSpan.FromMilliseconds(1), maxAttempts: 3), scheduleProxy);
		ITestSteps client = StepDeadlineProxy.Create(context, TimeSpan.FromMinutes(5), retryProxy);

		Task<string> resultTask = client.DoWorkAsync("payload");

		(_, _, StepScheduleOptions? options, _) = Assert.Single(context.ScheduleCalls);
		Assert.NotNull(options);
		Assert.True(options!.AbandonToken.HasValue);

		context.CompleteSchedule(0, "ok");
		Assert.Equal("ok", await resultTask.ConfigureAwait(true));
	}

	/// <summary>Each call must race against its own abandon token, not one left over from a previous call.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_CalledTwiceOnTheSameClient_EachCallGetsItsOwnAbandonToken()
	{
		DeadlineTestRunContext context = new();
		ITestSteps client = StepDeadlineProxy.Create(context, TimeSpan.FromMinutes(5), StepClientProxy.Create<ITestSteps>(context, null));

		Task<string> first = client.DoWorkAsync("payload-1");
		context.CompleteSchedule(0, "first");
		Assert.Equal("first", await first.ConfigureAwait(true));

		Task<string> second = client.DoWorkAsync("payload-2");
		context.CompleteSchedule(1, "second");
		Assert.Equal("second", await second.ConfigureAwait(true));

		Assert.Equal(2, context.ScheduleCalls.Count);
		CancellationToken firstToken = context.ScheduleCalls[0].Options!.AbandonToken!.Value;
		CancellationToken secondToken = context.ScheduleCalls[1].Options!.AbandonToken!.Value;
		Assert.NotEqual(firstToken, secondToken);
	}

	/// <summary>
	/// A step interface exercising every <see cref="StepDeadlineProxy"/> code path: <see cref="Task{TResult}"/>
	/// and bare <see cref="Task"/> racing, and the non-<see cref="Task"/> error path.
	/// </summary>
	internal interface ITestSteps
	{
		[Step(Name = "DoWork", Version = "1.0")]
		Task<string> DoWorkAsync(string input);

		[Step(Name = "DoVoidWork", Version = "1.0")]
		Task DoVoidWorkAsync(string input);

		string NotATaskMethod(string input);
	}

	/// <summary>
	/// A <see cref="WorkflowRunContext"/> whose <see cref="ScheduleStep{TResult}(string, string?, StepScheduleOptions, object?[])"/>
	/// and <see cref="CreateTimer{T}"/> calls each return a task the test completes explicitly, so both sides of
	/// <see cref="StepDeadlineProxy"/>'s race can be driven independently and in either order.
	/// </summary>
	private sealed class DeadlineTestRunContext : WorkflowRunContext
	{
		private readonly List<Action<object?>> _scheduleCompletions = [];
		private readonly List<Action> _timerCompletions = [];

		public List<(string Name, string? Version, StepScheduleOptions? Options, object?[] Parameters)> ScheduleCalls { get; } = [];

		public List<(DateTime FireAt, CancellationToken Token)> TimerRequests { get; } = [];

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "deadline-test-instance", ExecutionId = "deadline-test-execution" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime { get; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
			=> ScheduleStep<TResult>(name, version, new StepScheduleOptions(), parameters);

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
		{
			ScheduleCalls.Add((name, version, options, parameters));
			TaskCompletionSource<TResult> tcs = new();
			if (options.AbandonToken is { CanBeCanceled: true } abandonToken)
			{
				abandonToken.Register(() => tcs.TrySetCanceled(abandonToken));
			}

			_scheduleCompletions.Add(result => tcs.TrySetResult((TResult)result!));
			return tcs.Task;
		}

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default)
		{
			TimerRequests.Add((fireAt, cancellationToken));
			TaskCompletionSource<T> tcs = new();
			if (cancellationToken.CanBeCanceled)
			{
				cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
			}

			_timerCompletions.Add(() => tcs.TrySetResult(state));
			return tcs.Task;
		}

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => Guid.Empty;

		/// <summary>Resolves the <paramref name="callIndex"/>-th <see cref="ScheduleStep{TResult}(string, string?, StepScheduleOptions, object?[])"/> call with <paramref name="result"/>, as if the step it dispatched completed.</summary>
		public void CompleteSchedule(int callIndex, object? result) => _scheduleCompletions[callIndex](result);

		/// <summary>Resolves the <paramref name="timerIndex"/>-th <see cref="CreateTimer{T}"/> call, as if that durable timer fired for real.</summary>
		public void FireTimer(int timerIndex) => _timerCompletions[timerIndex]();
	}
}

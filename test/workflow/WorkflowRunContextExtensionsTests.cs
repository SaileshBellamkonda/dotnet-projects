// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowRunContextExtensions"/>'s own guard clauses and, for the two entry points that
/// accept a <see cref="StepRetryPolicy"/>/<see cref="StepCallOptions.Retry"/>, that they actually produce a
/// retrying proxy rather than a plain one — <c>StepClientProxyTests</c>/<c>RetryStepClientProxyTests</c> already
/// cover the two proxy layers themselves in depth, so this stays at the wiring level.
/// </summary>
public sealed class WorkflowRunContextExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateClient_NullContext_Throws()
		=> Assert.Throws<ArgumentNullException>(() => WorkflowRunContextExtensions.CreateClient<ITestSteps>(null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateClient_NonInterfaceType_Throws()
		=> Assert.Throws<InvalidOperationException>(() => new RecordingRunContext().CreateClient<string>());

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateClientWithOptions_NullOptions_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new RecordingRunContext().CreateClient<ITestSteps>(options: null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateClientWithOptions_NonInterfaceType_Throws()
		=> Assert.Throws<InvalidOperationException>(() => new RecordingRunContext().CreateClient<string>(new StepCallOptions()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableClient_ProducesAProxyThatActuallyRetries()
	{
		RecordingRunContext recording = new() { FailuresBeforeSuccess = 1, NextResult = "succeeded" };
		StepRetryPolicy policy = new(TimeSpan.FromMilliseconds(1), maxAttempts: 3);

		ITestSteps client = recording.CreateRetryableClient<ITestSteps>(policy);
		string result = await client.DoWorkAsync("payload");

		Assert.Equal("succeeded", result);
		Assert.Equal(2, recording.CallCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateClient_WithRetryOption_ProducesTheSameRetryingProxyAsCreateRetryableClient()
	{
		RecordingRunContext recording = new() { FailuresBeforeSuccess = 1, NextResult = "succeeded" };
		StepRetryPolicy policy = new(TimeSpan.FromMilliseconds(1), maxAttempts: 3);

		ITestSteps client = recording.CreateClient<ITestSteps>(new StepCallOptions { Retry = policy });
		string result = await client.DoWorkAsync("payload");

		Assert.Equal("succeeded", result);
		Assert.Equal(2, recording.CallCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateClient_WithNoRetryOption_ProducesAPlainProxy_NoRetryOnFailure()
	{
		RecordingRunContext recording = new() { FailuresBeforeSuccess = 1, NextResult = "unreached" };

		ITestSteps client = recording.CreateClient<ITestSteps>(new StepCallOptions());

		await Assert.ThrowsAsync<InvalidOperationException>(() => client.DoWorkAsync("payload"));
		Assert.Equal(1, recording.CallCount);
	}

	/// <summary>
	/// <see cref="StepCallOptions.TotalTimeout"/> is wired to the outermost layer, so a deadline that fires while
	/// waiting on a step throws <see cref="StepDeadlineExceededException"/>, and one that never fires still spans
	/// every attempt a <see cref="StepCallOptions.Retry"/> policy makes underneath it —
	/// <c>StepDeadlineProxyTests</c> already covers the proxy's own racing logic in depth, so this stays at the
	/// wiring level.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateClient_WithTotalTimeout_ThrowsStepDeadlineExceededExceptionWhenTheDeadlineFires()
	{
		DeadlineWiringRunContext context = new();
		ITestSteps client = context.CreateClient<ITestSteps>(new StepCallOptions { TotalTimeout = TimeSpan.FromMinutes(5) });

		Task<string> resultTask = client.DoWorkAsync("payload");
		context.FireDeadlineTimer();

		await Assert.ThrowsAsync<StepDeadlineExceededException>(() => resultTask);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateClient_WithTotalTimeoutAndRetry_TheDeadlineSpansEveryRetryAttempt()
	{
		DeadlineWiringRunContext context = new() { FailuresBeforeSuccess = 1 };
		StepRetryPolicy policy = new(TimeSpan.FromMilliseconds(1), maxAttempts: 3);
		ITestSteps client = context.CreateClient<ITestSteps>(new StepCallOptions { Retry = policy, TotalTimeout = TimeSpan.FromMinutes(5) });

		Task<string> resultTask = client.DoWorkAsync("payload");
		context.CompleteLastSchedule("succeeded-after-retry");

		Assert.Equal("succeeded-after-retry", await resultTask.ConfigureAwait(true));
		Assert.Equal(2, context.CallCount);
	}

	internal interface ITestSteps
	{
		[Step(Name = "DoWork", Version = "1.0")]
		Task<string> DoWorkAsync(string input);
	}

	/// <summary>A minimal <see cref="WorkflowRunContext"/> that schedules by directly running the step, failing the first <see cref="FailuresBeforeSuccess"/> attempts, and completes timers immediately for retry backoff.</summary>
	private sealed class RecordingRunContext : WorkflowRunContext
	{
		public int FailuresBeforeSuccess { get; set; }

		public object? NextResult { get; set; }

		public int CallCount { get; private set; }

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "i-1", ExecutionId = "e-1" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
		{
			CallCount++;
			return FailuresBeforeSuccess-- > 0
				? Task.FromException<TResult>(new InvalidOperationException($"scheduled failure for '{name}'"))
				: Task.FromResult((TResult)NextResult!);
		}

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
			=> ScheduleStep<TResult>(name, version, parameters);

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => Task.FromResult(state);

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => Guid.Empty;
	}

	/// <summary>
	/// A <see cref="WorkflowRunContext"/> whose scheduled steps stay pending until the test resolves them, and
	/// whose timers auto-complete unless their state is an <see langword="int"/> — the shape only
	/// <see cref="Internal.StepDeadlineProxy"/>'s own deadline timer uses (a retry's backoff timer carries a
	/// <see langword="string"/> label instead), so the deadline race can be driven explicitly while retry backoff
	/// still resolves instantly.
	/// </summary>
	private sealed class DeadlineWiringRunContext : WorkflowRunContext
	{
		private readonly List<Action<object?>> _scheduleCompletions = [];
		private Action? _deadlineTimerCompletion;

		public int CallCount { get; private set; }

		public int FailuresBeforeSuccess { get; set; }

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "deadline-wiring-instance", ExecutionId = "deadline-wiring-execution" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
			=> ScheduleStep<TResult>(name, version, new StepScheduleOptions(), parameters);

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
		{
			CallCount++;
			TaskCompletionSource<TResult> tcs = new();
			if (options.AbandonToken is { CanBeCanceled: true } abandonToken)
			{
				abandonToken.Register(() => tcs.TrySetCanceled(abandonToken));
			}

			if (FailuresBeforeSuccess-- > 0)
			{
				tcs.TrySetException(new InvalidOperationException($"scheduled failure for '{name}'"));
			}
			else
			{
				_scheduleCompletions.Add(result => tcs.TrySetResult((TResult)result!));
			}

			return tcs.Task;
		}

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default)
		{
			if (state is not int)
			{
				return Task.FromResult(state);
			}

			TaskCompletionSource<T> tcs = new();
			if (cancellationToken.CanBeCanceled)
			{
				cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
			}

			_deadlineTimerCompletion = () => tcs.TrySetResult(state);
			return tcs.Task;
		}

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => Guid.Empty;

		/// <summary>Resolves the most recently started, still-pending <see cref="ScheduleStep{TResult}(string, string?, StepScheduleOptions, object?[])"/> call with <paramref name="result"/>.</summary>
		public void CompleteLastSchedule(object? result) => _scheduleCompletions[^1](result);

		/// <summary>Fires <see cref="Internal.StepDeadlineProxy"/>'s own durable timer, as if its total timeout had genuinely elapsed.</summary>
		public void FireDeadlineTimer() => _deadlineTimerCompletion?.Invoke();
	}
}

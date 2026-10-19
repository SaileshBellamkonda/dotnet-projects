// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowRunContextExtensions.CreateRetryableSubWorkflowAsync{TResult}(WorkflowRunContext, string, string?, string?, object?, StepRetryPolicy)"/>'s instance-id
/// mangling: the first attempt uses a given explicit id unchanged, a retry suffixes it with
/// <c>:attempt-{k}</c>, a <see langword="null"/> id is left alone on every attempt, and retry exhaustion
/// rethrows the last failure unwrapped -- <c>StepRetryTests</c> already covers the underlying backoff and
/// exhaustion mechanics in depth, so this stays at the instance-id wiring level and the visibility each attempt asks for.
/// </summary>
public sealed class SubWorkflowRetryTests
{
	private static readonly StepRetryPolicy _fastRetryPolicy = new(TimeSpan.FromMilliseconds(1), maxAttempts: 3);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_SucceedsFirstAttempt_UsesTheGivenInstanceIdUnchanged()
	{
		RecordingRunContext context = new() { NextResult = "child-result" };

		string? result = await context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", "child-1", input: null, _fastRetryPolicy);

		Assert.Equal("child-result", result);
		(_, _, string? instanceId, _) = Assert.Single(context.SubWorkflowCalls);
		Assert.Equal("child-1", instanceId);
	}

	[Theory]
	[InlineData("child-1:attempt-2")]
	[InlineData("child-1:attempt-")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_AnInstanceIdContainingTheAttemptSuffixLiteral_ThrowsArgumentException(string instanceId)
	{
		RecordingRunContext context = new() { NextResult = "child-result" };

		ArgumentException thrown = await Assert.ThrowsAsync<ArgumentException>(
			() => context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", instanceId, input: null, _fastRetryPolicy));

		Assert.Equal("instanceId", thrown.ParamName);
		Assert.Empty(context.SubWorkflowCalls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_FailsThenSucceeds_TheRetryUsesTheAttemptSuffixedInstanceId()
	{
		RecordingRunContext context = new() { FailuresBeforeSuccess = 1, NextResult = "child-result" };

		string? result = await context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", "child-1", input: null, _fastRetryPolicy);

		Assert.Equal("child-result", result);
		Assert.Equal(2, context.SubWorkflowCalls.Count);
		Assert.Equal("child-1", context.SubWorkflowCalls[0].InstanceId);
		Assert.Equal("child-1:attempt-2", context.SubWorkflowCalls[1].InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_WithNoExplicitInstanceId_PassesNullOnEveryAttempt()
	{
		RecordingRunContext context = new() { FailuresBeforeSuccess = 1, NextResult = "child-result" };

		string? result = await context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", instanceId: null, input: null, _fastRetryPolicy);

		Assert.Equal("child-result", result);
		Assert.Equal(2, context.SubWorkflowCalls.Count);
		Assert.All(context.SubWorkflowCalls, call => Assert.Null(call.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_ExhaustingRetries_RethrowsTheLastFailureUnwrapped()
	{
		RecordingRunContext context = new() { FailuresBeforeSuccess = int.MaxValue };

		SubWorkflowFailedException thrown = await Assert.ThrowsAsync<SubWorkflowFailedException>(
			() => context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", "child-1", input: null, _fastRetryPolicy));

		Assert.Equal(_fastRetryPolicy.MaxAttempts, context.SubWorkflowCalls.Count);
		Assert.Equal("child-1:attempt-3", context.SubWorkflowCalls[^1].InstanceId);
		Assert.Equal("ChildWorkflow", thrown.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_WithoutOptions_AsksForAHiddenInstanceOnEveryAttempt()
	{
		RecordingRunContext context = new() { FailuresBeforeSuccess = 1, NextResult = "child-result" };

		await context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", "child-1", input: null, _fastRetryPolicy);

		Assert.Equal([true, true], context.RequestedHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_WithOptions_PassesThemOnEveryAttemptAndKeepsTheIdRule()
	{
		RecordingRunContext context = new() { FailuresBeforeSuccess = 1, NextResult = "child-result" };

		string? result = await context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", "child-1", input: null, _fastRetryPolicy, new SubWorkflowOptions { IsHidden = false });

		Assert.Equal("child-result", result);
		Assert.Equal([false, false], context.RequestedHidden);
		Assert.Equal(["child-1", "child-1:attempt-2"], context.SubWorkflowCalls.Select(call => call.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_WithNullOptions_ThrowsArgumentNullException()
	{
		RecordingRunContext context = new() { NextResult = "child-result" };

		ArgumentNullException thrown = await Assert.ThrowsAsync<ArgumentNullException>(
			() => context.CreateRetryableSubWorkflowAsync<string>("ChildWorkflow", "1.0", "child-1", input: null, _fastRetryPolicy, options: null!));

		Assert.Equal("options", thrown.ParamName);
		Assert.Empty(context.SubWorkflowCalls);
	}

	/// <summary>A minimal <see cref="WorkflowRunContext"/> that scripts <see cref="WorkflowRunContext.CreateSubWorkflow{TResult}(string, string?, string?, object?)"/> and completes timers immediately for retry backoff.</summary>
	private sealed class RecordingRunContext : WorkflowRunContext
	{
		private int _scheduleId;

		public List<(string Name, string? Version, string? InstanceId, object? Input)> SubWorkflowCalls { get; } = [];

		public List<bool> RequestedHidden { get; } = [];

		public int FailuresBeforeSuccess { get; set; }

		public object? NextResult { get; set; }

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "parent-instance", ExecutionId = "parent-execution" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input)
		{
			SubWorkflowCalls.Add((name, version, instanceId, input));
			_scheduleId++;
			return FailuresBeforeSuccess-- > 0
				? Task.FromException<TResult>(new SubWorkflowFailedException(_scheduleId, name, version, "failed", failureDetails: null))
				: Task.FromResult((TResult)NextResult!);
		}

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input, SubWorkflowOptions options)
		{
			RequestedHidden.Add(options.IsHidden);
			return CreateSubWorkflow<TResult>(name, version, instanceId, input);
		}

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => Task.FromResult(state);

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters) => throw new NotSupportedException();

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => Guid.Empty;
	}
}

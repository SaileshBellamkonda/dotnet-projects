// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// Records what the control handlers asked the client to do.
/// </summary>
/// <remarks>
/// Possible because <see cref="IWorkflowClient"/> is an interface: the start, terminate, suspend, resume, rewind
/// and raise-event handlers have a seam here instead of needing a live database.
/// <para>
/// Public because <c>Apps.Workflow.Server.Selenium.Tests</c> reuses this fixture via a
/// <c>ProjectReference</c>, matching this repo's fixture-reuse-over-duplication convention.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from Apps.Workflow.Server.Selenium.Tests via ProjectReference.")]
public sealed class FakeWorkflowClient : IWorkflowClient
{
	/// <summary>Gets the calls made, as <c>operation:instanceId:argument</c>.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets or sets the exception to throw from the next start, if any.</summary>
	public Exception? StartFailure { get; set; }

	/// <summary>Gets or sets the exception to throw from the next entity signal, if any.</summary>
	public Exception? SignalFailure { get; set; }

	/// <summary>Gets what the most recent start was given, or <see langword="null"/> before the first.</summary>
	public (string InstanceId, string Name, string? Version, object? Input, StartWorkflowOptions? Options)? LastStart { get; private set; }

	public Task<WorkflowInstanceId> StartWorkflowAsync(string name, string? version, object? input, CancellationToken cancellationToken = default)
		=> StartWorkflowAsync($"generated-{name}", name, version, input, cancellationToken);

	public Task<WorkflowInstanceId> StartWorkflowAsync(string instanceId, string name, string? version, object? input, CancellationToken cancellationToken = default)
		=> StartWorkflowAsync(instanceId, name, version, input, options: null, cancellationToken);

	public Task<WorkflowInstanceId> StartWorkflowAsync(string instanceId, string name, string? version, object? input, StartWorkflowOptions? options, CancellationToken cancellationToken = default)
	{
		Calls.Add($"start:{instanceId}:{Describe(input)}:{Describe(options)}");
		LastStart = (instanceId, name, version, input, options);
		return StartFailure is not null
			? Task.FromException<WorkflowInstanceId>(StartFailure)
			: Task.FromResult(new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" });
	}

	public Task TerminateAsync(string instanceId, string reason, CancellationToken cancellationToken = default) => Record("terminate", instanceId, reason);

	public Task SuspendAsync(string instanceId, string reason, CancellationToken cancellationToken = default) => Record("suspend", instanceId, reason);

	public Task ResumeAsync(string instanceId, string reason, CancellationToken cancellationToken = default) => Record("resume", instanceId, reason);

	public Task RaiseEventAsync(string instanceId, string eventName, object? input, CancellationToken cancellationToken = default)
		// Unwrapped rather than stringified, which is itself the assertion: a bare string reaching here would mean
		// the handler skipped the wrapper, and the real client would then JSON-encode it into a string literal.
		=> Record($"raise:{eventName}", instanceId, Describe(input));

	public Task RewindAsync(string instanceId, string reason, CancellationToken cancellationToken = default) => Record("rewind", instanceId, reason);

	/// <summary>Gets or sets a value indicating whether this client takes a run again and its preview, as a client written before they existed does not.</summary>
	public bool SupportsRerun { get; set; }

	public Task RerunFromAsync(string instanceId, string expectedExecutionId, long sequenceNumber, string reason, CancellationToken cancellationToken = default)
		=> SupportsRerun
			? Record("rerun", instanceId, $"{expectedExecutionId}:{sequenceNumber}")
			: throw new NotSupportedException($"'{nameof(FakeWorkflowClient)}' cannot run an execution again from a task.");

	/// <summary>Gets or sets the history a plan is made from, or <see langword="null"/> for an empty one, which the planner refuses.</summary>
	public IReadOnlyList<WorkflowHistoryEnvelope>? PlanHistory { get; set; }

	public Task<WorkflowRerunPlan> PlanRerunAsync(string instanceId, string expectedExecutionId, long sequenceNumber, CancellationToken cancellationToken = default)
	{
		if (!SupportsRerun)
		{
			throw new NotSupportedException($"'{nameof(FakeWorkflowClient)}' cannot run an execution again from a task.");
		}

		Calls.Add($"plan:{instanceId}:{expectedExecutionId}:{sequenceNumber}");
		IReadOnlyList<WorkflowEvent> history = PlanHistory is null
			? []
			: [.. PlanHistory.Select(static envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!)];
		return Task.FromResult(WorkflowRerunPlanner.Plan(history, sequenceNumber, DateTime.UtcNow));
	}

	public Task ForceReleaseEntityLockAsync(string instanceId, string lockedBy, string reason, CancellationToken cancellationToken = default)
		=> Record("forceReleaseLock", instanceId, $"{lockedBy}:{reason}");

	public Task SignalEntityAsync(string instanceId, string operationName, object? input, DateTime? deliverAt = null, CancellationToken cancellationToken = default)
		=> SignalFailure is not null
			? Task.FromException(SignalFailure)
			: Record($"signal:{operationName}", instanceId, $"{Describe(input)}:{deliverAt?.ToString("O", CultureInfo.InvariantCulture) ?? "<null>"}");

	public Task<WorkflowSnapshot?> GetStateAsync(string instanceId, string? executionId = null, CancellationToken cancellationToken = default)
		=> Task.FromResult<WorkflowSnapshot?>(null);

	public Task<WorkflowSnapshot?> WaitForCompletionAsync(string instanceId, string? executionId, TimeSpan timeout, CancellationToken cancellationToken = default)
		=> Task.FromResult<WorkflowSnapshot?>(null);

	public Task<WorkflowPurgeResult> PurgeAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
		=> Task.FromResult(new WorkflowPurgeResult(0));

	private static string Describe(object? input) => input switch
	{
		PreSerializedPayload payload => payload.Text ?? "<null>",
		null => "<null>",
		_ => $"<UNWRAPPED {input.GetType().Name}: {input}>",
	};

	private static string Describe(StartWorkflowOptions? options) => options is null
		? "<no-options>"
		// Normalized to UTC before formatting: a REST-deserialized DateTime with an explicit offset arrives as
		// Kind.Local (converted to the server's own time zone by System.Text.Json's default DateTime converter),
		// not Kind.Utc -- ToString("O") on that would render the same instant in a machine-dependent offset,
		// which is exactly the kind of thing a recorded test call must not depend on.
		: $"tags={options.Tags?.Count ?? 0}:startAt={options.StartAt?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? "<null>"}:reuseIfStatus={options.ReuseIfStatus?.ToString() ?? "<null>"}";

	private Task Record(string operation, string instanceId, string argument)
	{
		Calls.Add($"{operation}:{instanceId}:{argument}");
		return Task.CompletedTask;
	}
}

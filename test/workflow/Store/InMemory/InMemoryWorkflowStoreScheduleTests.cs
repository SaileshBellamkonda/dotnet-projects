// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests what the in-memory store does with schedules where the conformance kit has no case. The expectations are what
/// the routines of the PostgreSQL store do.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreScheduleTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _time = new();
	private readonly InMemoryWorkflowStore _store;

	public InMemoryWorkflowStoreScheduleTests()
		=> _store = new InMemoryWorkflowStore(new InMemoryWorkflowStoreOptions { HubName = "schedules" }, timeProvider: _time);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	// The routine filters with LIKE, which knows no reserved name. Only the allowed names of a caller leave it out.
	[Fact]
	public async Task QuerySchedulesAsync_ByWorkflowNamePattern_ListsTheReservedEntityCallName()
	{
		await CreateAsync("calls", WorkflowNamePatterns.ENTITY_CALL_WORKFLOW_NAME);

		WorkflowScheduleQueryResult filtered = await _store.QuerySchedulesAsync(
			new WorkflowScheduleQuery { WorkflowNamePattern = "Workflow/*" }, TestContext.Current.CancellationToken);
		WorkflowScheduleQueryResult restricted = await _store.QuerySchedulesAsync(
			new WorkflowScheduleQuery { AllowedNamePatterns = ["Workflow/*"] }, TestContext.Current.CancellationToken);

		Assert.Equal("calls", Assert.Single(filtered.Schedules).Definition.Id);
		Assert.Empty(restricted.Schedules);
	}

	// An actor nobody named is not kept from the change before, and an empty one names nobody.
	[Fact]
	public async Task SetSchedulePausedAsync_WithoutAnActor_NamesNobody()
	{
		await CreateAsync("nightly", "Order", actor: "alice");

		WorkflowSchedule? paused = await _store.SetSchedulePausedAsync("nightly", true, null, null, "", TestContext.Current.CancellationToken);

		Assert.NotNull(paused);
		Assert.Equal("alice", paused.CreatedBy);
		Assert.Null(paused.UpdatedBy);
	}

	private async Task CreateAsync(string id, string workflowName, DateTime? nextDueAt = null, string? actor = null)
		=> _ = await _store.CreateScheduleAsync(
			new WorkflowScheduleDefinition { Id = id, WorkflowName = workflowName, Cron = "0 0 * * *" },
			nextDueAt,
			actor,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
}

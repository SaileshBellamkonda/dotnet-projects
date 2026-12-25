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
	private static readonly TimeSpan _lease = TimeSpan.FromMinutes(1);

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

	[Fact]
	public async Task TryClaimDueScheduleAsync_TakesDueTimesAndLeasesFromTheClockOfTheStore()
	{
		await CreateAsync("nightly", "Order", _time.Now.AddHours(1));
		Assert.Null(await ClaimAsync());

		_time.Advance(TimeSpan.FromHours(1));
		WorkflowScheduleClaim? first = await ClaimAsync();
		Assert.Null(await ClaimAsync());
		_time.Advance(_lease);
		WorkflowScheduleClaim? second = await ClaimAsync();

		Assert.NotNull(first);
		Assert.NotNull(second);
		Assert.Equal(_time.Now - _lease, first.Now);
		Assert.NotEqual(first.LockToken, second.LockToken);
	}

	// The routine compares the token only: a round that outlived its lease still counts until another claim is made.
	[Fact]
	public async Task CompleteScheduleRoundAsync_HoldsItsTokenUntilAnotherClaim()
	{
		await CreateAsync("nightly", "Order", _time.Now);
		WorkflowScheduleClaim? claim = await ClaimAsync();
		Assert.NotNull(claim);
		_time.Advance(_lease * 2);

		Assert.Null(await CompleteAsync(Round(claim) with { LockToken = "not a token" }));
		Assert.NotNull(await CompleteAsync(Round(claim)));
	}

	[Fact]
	public async Task CompleteScheduleRoundAsync_DropsATerminationForAnIdWithoutAnInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateAsync("nightly", "Order", _time.Now);
		WorkflowScheduleClaim? claim = await ClaimAsync();
		Assert.NotNull(claim);
		// Due later, so that a queued one would survive the creation of an instance under the id.
		WorkflowOutboundMessage termination = new() { TargetInstanceId = "later", Payload = "terminate", AvailableAt = _time.Now.AddHours(1) };

		Assert.NotNull(await CompleteAsync(Round(claim) with { Starts = [Start("first")], Terminations = [termination] }));
		await _store.CreateWorkflowAsync(Start("later"), ct);
		_time.Advance(TimeSpan.FromHours(2));
		Dictionary<string, string[]> waiting = [];
		while (await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, ct) is { } work)
		{
			waiting.Add(work.InstanceId, [.. work.Messages.Select(message => message.Payload)]);
		}

		Assert.Equal(["start later"], waiting["later"]);
		Assert.Equal(["start first"], waiting["first"]);
	}

	// A request says which statuses let it replace an instance. A scheduled start replaces none and does not read them.
	[Fact]
	public async Task CompleteScheduleRoundAsync_WithAStartGivenTwice_CreatesItOnce()
	{
		await CreateAsync("nightly", "Order", _time.Now);
		WorkflowScheduleClaim? claim = await ClaimAsync();
		Assert.NotNull(claim);
		CreateWorkflowRequest start = Start("first") with { DedupeStatuses = [WorkflowStatus.Running] };

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? outcomes = await CompleteAsync(Round(claim) with { Starts = [start, start] });

		Assert.Equal([KeyValuePair.Create("first", WorkflowScheduleStartStatus.Created)], outcomes);
		WorkflowSchedule? after = await _store.GetScheduleAsync("nightly", TestContext.Current.CancellationToken);
		Assert.Equal(["first"], after?.RecentInstanceIds);
	}

	[Fact]
	public async Task StartScheduledAsync_SignalsTheNewInstanceToAWatch()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IAsyncEnumerator<WorkflowChange> watch = _store.WatchAsync(new WorkflowChangeFilter(), ct).GetAsyncEnumerator(ct);
		await using (watch.ConfigureAwait(true))
		{
			Assert.True(await watch.MoveNextAsync());

			await CreateAsync("nightly", "Order");
			await _store.StartScheduledAsync("nightly", 1, [Start("first")], ct);

			Assert.True(await watch.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), ct));
			Assert.Equal(new WorkflowChange { InstanceId = "first", ExecutionId = "first-run", Kind = WorkflowChangeKind.Created }, watch.Current);
		}
	}

	private CreateWorkflowRequest Start(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = instanceId + "-run",
		ExecutionCreatedAt = _time.Now,
		Name = "Order",
		Version = "1.0",
		StartMessagePayload = "start " + instanceId,
		DedupeStatuses = [],
	};

	private static WorkflowScheduleRound Round(WorkflowScheduleClaim claim) => new()
	{
		ScheduleId = claim.Schedule.Definition.Id,
		LockToken = claim.LockToken,
		NextDueAt = null,
		NextActionAt = null,
		LastDueAt = null,
		BufferedDueAt = null,
		LastError = null,
	};

	private Task<WorkflowScheduleClaim?> ClaimAsync()
		=> _store.TryClaimDueScheduleAsync(_lease, TestContext.Current.CancellationToken);

	private Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteAsync(WorkflowScheduleRound round)
		=> _store.CompleteScheduleRoundAsync(round, TestContext.Current.CancellationToken);

	private async Task CreateAsync(string id, string workflowName, DateTime? nextDueAt = null, string? actor = null)
		=> _ = await _store.CreateScheduleAsync(
			new WorkflowScheduleDefinition { Id = id, WorkflowName = workflowName, Cron = "0 0 * * *" },
			nextDueAt,
			actor,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
}

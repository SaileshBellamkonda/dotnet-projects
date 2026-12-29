// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves that a <see cref="TimeProvider"/> the host registers reaches the worker and every registered <see cref="WorkflowClient"/>.
/// </summary>
/// <remarks>
/// The registered clock stands in the year 2000, so a time read from the system clock cannot pass by chance. Its timers are the real ones of the base class, so the worker keeps polling.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InjectedTimeProviderTests
{
	private const string TENANT = "tenant-a";

	private static readonly DateTimeOffset _now = new(2000, 1, 1, 12, 0, 0, TimeSpan.Zero);

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	[Theory]
	[InlineData(null)]
	[InlineData(TENANT)]
	public async Task AddWorkflowClient_RegisteredTimeProvider_StampsTheStart(string? serviceKey)
	{
		ScriptedWorkflowStore store = new();
		ServiceCollection services = Services(store, serviceKey);
		services.AddWorkflowClient(serviceKey);

		await AssertStartIsStampedAsync(services, store, serviceKey).ConfigureAwait(true);
	}

	// The maintenance steps register a client of their own, for a host that does not call AddWorkflowClient.
	[Theory]
	[InlineData(null)]
	[InlineData(TENANT)]
	public async Task AddWorkflowMaintenanceSteps_RegisteredTimeProvider_StampsTheStart(string? serviceKey)
	{
		ScriptedWorkflowStore store = new();
		ServiceCollection services = Services(store, serviceKey);
		new WorkflowWorkerBuilder(services).AddWorkflowMaintenanceSteps(serviceKey);

		await AssertStartIsStampedAsync(services, store, serviceKey).ConfigureAwait(true);
	}

	[Fact]
	public async Task CreateScheduleAsync_RegisteredTimeProvider_SetsTheFirstDueTimeFromIt()
	{
		ScheduleStore store = new();
		ServiceCollection services = Services(store, serviceKey: null);
		services.AddWorkflowClient();
		using ServiceProvider provider = services.BuildServiceProvider();

		WorkflowSchedule created = await provider.GetRequiredService<WorkflowClient>().CreateScheduleAsync(
			new WorkflowScheduleDefinition { Id = "report", WorkflowName = "Report", Cron = "30 * * * *" },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(_now.UtcDateTime.AddMinutes(30), created.NextDueAt);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(TENANT)]
	public async Task AddWorkflowWorker_RegisteredTimeProvider_StampsTheTurn(string? serviceKey)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowStore store = new();
		ServiceCollection services = Services(store, serviceKey);
		services.AddWorkflowWorker(builder => builder.AddWorkflow(_ => new ReturningWorkflow(), "Returning", "1"), serviceKey);
		using ServiceProvider provider = services.BuildServiceProvider();
		store.EnqueueWorkflow(StartClaim());
		WorkflowWorker worker = provider.GetRequiredKeyedService<WorkflowWorker>(serviceKey);

		await worker.StartAsync(ct).ConfigureAwait(true);
		WorkflowStoreCheckpoint checkpoint;
		try
		{
			checkpoint = await store.CheckpointFor("wf-1").WaitAsync(_timeout, ct).ConfigureAwait(true);
		}
		finally
		{
			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		}

		TurnStartedRecord turn = Assert.Single(checkpoint.NewHistoryEvents
			.Select(static envelope => JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent)))
			.OfType<TurnStartedRecord>());
		Assert.Equal(_now.UtcDateTime, turn.Timestamp);
	}

	private static ServiceCollection Services(IWorkflowStore store, string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(new Year2000TimeProvider());
		services.AddKeyedSingleton(serviceKey, store);
		return services;
	}

	private static async Task AssertStartIsStampedAsync(ServiceCollection services, ScriptedWorkflowStore store, string? serviceKey)
	{
		using ServiceProvider provider = services.BuildServiceProvider();

		await provider.GetRequiredKeyedService<WorkflowClient>(serviceKey)
			.StartWorkflowAsync("Returning", "1", input: null, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(_now.UtcDateTime, Assert.Single(store.Created).ExecutionCreatedAt);
	}

	private static WorkflowClaim StartClaim()
	{
		WorkflowInstanceId instance = new() { InstanceId = "wf-1", ExecutionId = "ex-1" };
		ExecutionStartedRecord started = new() { EventId = -1, Name = "Returning", Version = "1", Instance = instance };

		return new WorkflowClaim
		{
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId,
			ExecutionCreatedAt = _now.UtcDateTime,
			LockToken = "tok-1",
			LockedUntil = _now.UtcDateTime.AddMinutes(10),
			Messages = [new WorkflowMessageEnvelope { MessageId = "m-0", Payload = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage { Event = started, Instance = instance })! }],
		};
	}

	private sealed class Year2000TimeProvider : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => _now;
	}

	private sealed class ReturningWorkflow : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => Task.FromResult<string?>(null);
	}

	/// <summary>A <see cref="ScriptedWorkflowStore"/> that accepts a new schedule and refuses every other schedule call.</summary>
	private sealed class ScheduleStore : ScriptedWorkflowStore, IWorkflowScheduleStore
	{
		public Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
			=> Task.FromResult(new WorkflowSchedule { Definition = definition, Revision = 1, NextDueAt = nextDueAt, CreatedAt = _now.UtcDateTime, UpdatedAt = _now.UtcDateTime });

		public Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();
	}
}

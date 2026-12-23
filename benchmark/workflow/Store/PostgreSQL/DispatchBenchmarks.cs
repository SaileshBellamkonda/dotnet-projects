// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Measures what the dispatch path of the PostgreSQL store costs: a claim cycle and a step cycle with 32 concurrent
/// clients, and the time it takes a waiting worker to wake up.
/// </summary>
/// <remarks>
/// The throughput benchmarks report the time per cycle across all clients, so <c>Op/s</c> is cycles per second.
/// <see cref="WakeUpAsync"/> fails on scripts that send no notification; leave it out there with <c>--filter "*CycleAsync"</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet runs public classes only: it generates a program that references them.")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "BenchmarkDotNet calls the cleanup method, which disposes the environment.")]
public class DispatchBenchmarks
{
	private const int CLIENTS = 32;

	private const int CLAIM_CYCLES_PER_CLIENT = 25;

	private const int STEP_ROUNDS = 10;

	private const int WAKE_UPS = 100;

	private const string START_PAYLOAD = """{"eventType":"ExecutionStarted"}""";

	private static readonly TimeSpan _claimTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _wakeUpTimeout = TimeSpan.FromSeconds(5);

	private StoreEnvironment _environment = null!;

	private IWorkflowStore Store => _environment.Store;

	/// <summary>Starts the server and the store.</summary>
	/// <returns>A task that completes when the store is ready.</returns>
	[GlobalSetup]
	public async Task SetupAsync() => _environment = await StoreEnvironment.StartAsync().ConfigureAwait(false);

	/// <summary>Stops the store and removes the server.</summary>
	/// <returns>A task that completes when both are gone.</returns>
	[GlobalCleanup]
	public async Task CleanupAsync() => await _environment.DisposeAsync().ConfigureAwait(false);

	/// <summary>Each client creates an instance, claims one that waits and checkpoints it as completed.</summary>
	/// <returns>A task that completes when every client has done its cycles.</returns>
	[Benchmark(OperationsPerInvoke = CLIENTS * CLAIM_CYCLES_PER_CLIENT)]
	public Task ClaimCycleAsync() => RunClientsAsync(async () =>
	{
		for (int cycle = 0; cycle < CLAIM_CYCLES_PER_CLIENT; cycle++)
		{
			await CreateInstanceAsync().ConfigureAwait(false);
			WorkflowClaim claim = await ClaimWorkflowAsync().ConfigureAwait(false);
			await CheckpointAsync(claim, sequenceNumber: 0, WorkflowStatus.Completed).ConfigureAwait(false);
		}
	});

	/// <summary>
	/// Each cycle takes one instance from its creation through one step: schedule, claim and complete the step, then claim the
	/// instance again and complete it.
	/// </summary>
	/// <returns>A task that completes when every round is done.</returns>
	[Benchmark(OperationsPerInvoke = CLIENTS * STEP_ROUNDS)]
	public async Task StepCycleAsync()
	{
		for (int round = 0; round < STEP_ROUNDS; round++)
		{
			// Two phases: while the first runs, every instance a client can claim is a new one that needs its step.
			await RunClientsAsync(async () =>
			{
				await CreateInstanceAsync().ConfigureAwait(false);
				WorkflowClaim claim = await ClaimWorkflowAsync().ConfigureAwait(false);
				await CheckpointAsync(claim, sequenceNumber: 0, WorkflowStatus.Running, scheduleStep: true).ConfigureAwait(false);
			}).ConfigureAwait(false);

			await RunClientsAsync(async () =>
			{
				StepClaim step = await Store.TryClaimStepAsync(_claimTimeout).ConfigureAwait(false)
					?? throw new InvalidOperationException("No step to claim.");
				await Store.CompleteStepAsync(new StepCompletion
				{
					MessageId = step.MessageId,
					LockToken = step.LockToken,
					Response = new WorkflowOutboundMessage { TargetInstanceId = step.InstanceId, Payload = """{"eventType":"StepCompleted"}""" },
				}).ConfigureAwait(false);
				WorkflowClaim claim = await ClaimWorkflowAsync().ConfigureAwait(false);
				await CheckpointAsync(claim, sequenceNumber: 1, WorkflowStatus.Completed).ConfigureAwait(false);
			}).ConfigureAwait(false);
		}
	}

	/// <summary>A worker waits for work and a message is sent: the time from the send to the worker waking up.</summary>
	/// <returns>A task that completes after the last wake-up.</returns>
	/// <exception cref="InvalidOperationException">A waiter ran into its timeout, so its signal was lost.</exception>
	[Benchmark(OperationsPerInvoke = WAKE_UPS)]
	public async Task WakeUpAsync()
	{
		// No instance has this id, so the messages wake the waiter and leave nothing to claim.
		WorkflowOutboundMessage[] messages = [new WorkflowOutboundMessage { TargetInstanceId = "wake-up", Payload = """{"eventType":"EventRaised"}""" }];
		for (int wakeUp = 0; wakeUp < WAKE_UPS; wakeUp++)
		{
			long started = Stopwatch.GetTimestamp();

			// The waiter is registered before the call returns, so the send cannot pass it by.
			Task woken = _environment.Signal.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, _wakeUpTimeout);
			await Store.SendMessagesAsync(messages).ConfigureAwait(false);
			await woken.ConfigureAwait(false);

			if (Stopwatch.GetElapsedTime(started) >= _wakeUpTimeout)
			{
				throw new InvalidOperationException("The waiting worker was not signalled.");
			}
		}
	}

	private static Task RunClientsAsync(Func<Task> client)
		=> Task.WhenAll(Enumerable.Range(0, CLIENTS).Select(_ => Task.Run(client)));

	private Task CreateInstanceAsync() => Store.CreateWorkflowAsync(new CreateWorkflowRequest
	{
		InstanceId = Guid.NewGuid().ToString("N"),
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = "Benchmark",
		Version = "1.0",
		StartMessagePayload = START_PAYLOAD,
		DedupeStatuses = [],
	});

	private async Task<WorkflowClaim> ClaimWorkflowAsync()
		=> await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _claimTimeout).ConfigureAwait(false)
			?? throw new InvalidOperationException("No instance to claim.");

	private Task CheckpointAsync(WorkflowClaim claim, long sequenceNumber, WorkflowStatus status, bool scheduleStep = false)
	{
		DateTime now = DateTime.UtcNow;
		return Store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [new WorkflowHistoryEnvelope { SequenceNumber = sequenceNumber, Payload = START_PAYLOAD }],
			ConsumedMessageIds = [.. claim.Messages.Select(static message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = scheduleStep ? [new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = """{"eventType":"StepScheduled"}""" }] : [],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = "Benchmark",
				Version = "1.0",
				Status = status,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = now,
				CompletedTime = status == WorkflowStatus.Completed ? now : default,
			},
		});
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Measures step pickup on the PostgreSQL store: claims from a preloaded ready backlog, and checkpoints that schedule steps.
/// </summary>
/// <remarks>
/// <para>
/// <c>Op/s</c> is claims or checkpoints per second across all clients. Each call is also timed on its own, and the cleanup
/// writes the p50 and p99 of the calls of the measured iterations to the log, on a line that starts with <c>// Latency</c>.
/// </para>
/// <para>
/// Only members every version of the store has are used, so this file, <c>StepLatencies.cs</c> and
/// <c>StoreEnvironment.cs</c> also compile against an older tree for a comparison.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet runs public classes only: it generates a program that references them.")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "BenchmarkDotNet calls the cleanup method, which disposes the environment.")]
public class StepPickupBenchmarks
{
	private const int BACKLOG = 10_000;

	private const int CLAIMS = 3_200;

	private const int CHECKPOINTS = 640;

	private const int STEPS_PER_CHECKPOINT = 5;

	private const int SEED_STEPS_PER_CHECKPOINT = 100;

	// The iteration count of the job in Program.cs. Warmup iterations come first and are left out of the percentiles.
	private const int MEASURED_ITERATIONS = 15;

	private const string PAYLOAD = """{"eventType":"ExecutionStarted"}""";

	private static readonly TimeSpan _claimTimeout = TimeSpan.FromSeconds(30);

	private readonly StepLatencies _latencies = new(MEASURED_ITERATIONS);

	private StoreEnvironment _environment = null!;

	private StepClaim[] _claimed = [];

	private WorkflowClaim[] _workflows = [];

	private int _steps;

	private string _measured = string.Empty;

	/// <summary>Gets or sets the number of clients that claim or checkpoint at the same time.</summary>
	/// <value>The number of concurrent clients.</value>
	[Params(16, 32)]
	public int Clients { get; set; }

	private IWorkflowStore Store => _environment.Store;

	/// <summary>Starts the server and the store and preloads the ready backlog.</summary>
	/// <returns>A task that completes when the backlog is queued.</returns>
	[GlobalSetup]
	public async Task SetupAsync()
	{
		_environment = await StoreEnvironment.StartAsync().ConfigureAwait(false);
		await ConfigureAsync(Store).ConfigureAwait(false);
		await SeedAsync(BACKLOG).ConfigureAwait(false);
	}

	/// <summary>Writes the latency percentiles, stops the store and removes the server.</summary>
	/// <returns>A task that completes when both are gone.</returns>
	[GlobalCleanup]
	public async Task CleanupAsync()
	{
		Console.WriteLine($"// Latency {GetType().Name}.{_measured} {Describe()}: {_latencies.Summarize()}");
		await _environment.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>Reclaims dead rows, so that every iteration of the claim benchmark starts alike.</summary>
	/// <returns>A task that completes when the database is vacuumed.</returns>
	// BenchmarkDotNet takes no asynchronous iteration method.
	[IterationSetup(Target = nameof(ClaimAsync))]
	public void PrepareClaims() => PrepareClaimsAsync().GetAwaiter().GetResult();

	private async Task PrepareClaimsAsync()
	{
		_measured = nameof(ClaimAsync);
		_claimed = new StepClaim[CLAIMS];
		_latencies.StartIteration(CLAIMS);
		await _environment.VacuumAsync().ConfigureAwait(false);
	}

	/// <summary>The clients claim steps from the ready backlog.</summary>
	/// <returns>A task that completes when every claim is made.</returns>
	/// <exception cref="InvalidOperationException">No step was left to claim.</exception>
	[Benchmark(OperationsPerInvoke = CLAIMS)]
	public Task ClaimAsync() => RunClientsAsync(CLAIMS, async index =>
	{
		long started = Stopwatch.GetTimestamp();
		_claimed[index] = await ClaimStepAsync().ConfigureAwait(false);
		_latencies.Record(index, Stopwatch.GetElapsedTime(started));
	});

	/// <summary>Completes the claimed steps and queues as many new ones, so that the backlog keeps its size.</summary>
	/// <returns>A task that completes when the backlog is full again.</returns>
	// BenchmarkDotNet takes no asynchronous iteration method.
	[IterationCleanup(Target = nameof(ClaimAsync))]
	public void Refill() => RefillAsync().GetAwaiter().GetResult();

	private async Task RefillAsync()
	{
		await RunClientsAsync(CLAIMS, index => CompleteAsync(_claimed[index])).ConfigureAwait(false);
		await SeedAsync(CLAIMS).ConfigureAwait(false);
	}

	/// <summary>Creates and claims the instances whose checkpoints schedule steps.</summary>
	/// <returns>A task that completes when every instance is claimed.</returns>
	// BenchmarkDotNet takes no asynchronous iteration method.
	[IterationSetup(Target = nameof(ScheduleAsync))]
	public void PrepareCheckpoints() => PrepareCheckpointsAsync().GetAwaiter().GetResult();

	private async Task PrepareCheckpointsAsync()
	{
		_measured = nameof(ScheduleAsync);
		_latencies.StartIteration(CHECKPOINTS);
		_workflows = await ClaimNewInstancesAsync(CHECKPOINTS).ConfigureAwait(false);
		await _environment.VacuumAsync().ConfigureAwait(false);
	}

	/// <summary>The clients checkpoint instances, each checkpoint scheduling a few steps.</summary>
	/// <returns>A task that completes when every checkpoint is committed.</returns>
	[Benchmark(OperationsPerInvoke = CHECKPOINTS)]
	public Task ScheduleAsync() => RunClientsAsync(CHECKPOINTS, async index =>
	{
		long started = Stopwatch.GetTimestamp();
		await CheckpointAsync(_workflows[index], STEPS_PER_CHECKPOINT).ConfigureAwait(false);
		_latencies.Record(index, Stopwatch.GetElapsedTime(started));
	});

	/// <summary>Claims and completes as many steps as the checkpoints scheduled, so that the backlog keeps its size.</summary>
	/// <returns>A task that completes when the steps are completed.</returns>
	// BenchmarkDotNet takes no asynchronous iteration method.
	[IterationCleanup(Target = nameof(ScheduleAsync))]
	public void Drain() => DrainAsync().GetAwaiter().GetResult();

	private Task DrainAsync() => RunClientsAsync(
		CHECKPOINTS * STEPS_PER_CHECKPOINT,
		async _ => await CompleteAsync(await ClaimStepAsync().ConfigureAwait(false)).ConfigureAwait(false));

	/// <summary>Sets the hub up before the backlog is queued.</summary>
	/// <param name="store">The started store.</param>
	/// <returns>A task that completes when the hub is set up.</returns>
	protected virtual Task ConfigureAsync(IWorkflowStore store) => Task.CompletedTask;

	/// <summary>Creates the message of one scheduled step.</summary>
	/// <param name="instanceId">The instance that schedules the step.</param>
	/// <param name="index">The number of steps scheduled before this one.</param>
	/// <returns>The step message.</returns>
	protected virtual WorkflowOutboundMessage CreateStep(string instanceId, int index)
		=> new() { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" };

	/// <summary>Names the parameters of this run.</summary>
	/// <returns>The parameters, as text.</returns>
	protected virtual string Describe() => $"Clients={Clients}";

	private Task RunClientsAsync(int operations, Func<int, Task> operation)
	{
		int next = -1;
		return Task.WhenAll(Enumerable.Range(0, Clients).Select(_ => Task.Run(async () =>
		{
			for (int index = Interlocked.Increment(ref next); index < operations; index = Interlocked.Increment(ref next))
			{
				await operation(index).ConfigureAwait(false);
			}
		})));
	}

	private async Task SeedAsync(int steps)
	{
		WorkflowClaim[] workflows = await ClaimNewInstancesAsync((steps + SEED_STEPS_PER_CHECKPOINT - 1) / SEED_STEPS_PER_CHECKPOINT).ConfigureAwait(false);
		await RunClientsAsync(
			workflows.Length,
			index => CheckpointAsync(workflows[index], Math.Min(SEED_STEPS_PER_CHECKPOINT, steps - (index * SEED_STEPS_PER_CHECKPOINT)))).ConfigureAwait(false);
	}

	private async Task<WorkflowClaim[]> ClaimNewInstancesAsync(int count)
	{
		await RunClientsAsync(count, _ => Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = Guid.NewGuid().ToString("N"),
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Benchmark",
			Version = "1.0",
			StartMessagePayload = PAYLOAD,
			DedupeStatuses = [],
		})).ConfigureAwait(false);

		WorkflowClaim[] claims = new WorkflowClaim[count];
		await RunClientsAsync(count, async index => claims[index] =
			await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _claimTimeout).ConfigureAwait(false)
				?? throw new InvalidOperationException("No instance to claim.")).ConfigureAwait(false);
		return claims;
	}

	private async Task<StepClaim> ClaimStepAsync()
		=> await Store.TryClaimStepAsync(_claimTimeout).ConfigureAwait(false)
			?? throw new InvalidOperationException("No step to claim.");

	// No instance has the target id, so the response leaves no workflow to claim.
	private Task CompleteAsync(StepClaim step) => Store.CompleteStepAsync(new StepCompletion
	{
		MessageId = step.MessageId,
		LockToken = step.LockToken,
		Response = new WorkflowOutboundMessage { TargetInstanceId = "completed", Payload = """{"eventType":"StepCompleted"}""" },
	});

	private Task CheckpointAsync(WorkflowClaim claim, int steps)
	{
		int first = Interlocked.Add(ref _steps, steps) - steps;
		return Store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = PAYLOAD }],
			ConsumedMessageIds = [.. claim.Messages.Select(static message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [.. Enumerable.Range(first, steps).Select(index => CreateStep(claim.InstanceId, index))],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = "Benchmark",
				Version = "1.0",
				Status = WorkflowStatus.Running,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
			},
		});
	}
}

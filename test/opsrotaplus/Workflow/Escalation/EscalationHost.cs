// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow;
using GoldBull.Workflow.History;
using GoldBull.Workflow.Store;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Runs the escalation workflow on the in-memory store with a clock the test moves.
/// </summary>
internal sealed class EscalationHost : IAsyncDisposable
{
	public const int RunNumber = 3;

	// Only the timers of level delays are longer than this; retries and send time limits are not.
	private static readonly TimeSpan _shortestLevelDelay = TimeSpan.FromMinutes(1);

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);

	private readonly ServiceProvider _provider;
	private readonly OffsetTimeProvider _clock;
	private readonly CancellationTokenSource _limit;
	private string _executionId = string.Empty;

	private EscalationHost(ServiceProvider provider, OffsetTimeProvider clock, CancellationTokenSource limit)
	{
		_provider = provider;
		_clock = clock;
		_limit = limit;
	}

	private static string InstanceId => EscalationNames.InstanceId(FakeEscalationSteps.AlertId, RunNumber);

	private WorkflowClient Client => _provider.GetRequiredService<WorkflowClient>();

	public static async Task<EscalationHost> StartAsync(
		FakeEscalationSteps steps,
		TimeSpan? sendTimeout = null,
		int repeats = 0,
		int maxReassignments = 5,
		TimeSpan deliveryCheckAfter = default,
		bool watch = false)
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		OffsetTimeProvider clock = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddLogging();
		services.Configure<OpsRotaPlusStepsOptions>(options => options.SendTimeout = sendTimeout ?? options.SendTimeout);
		services.AddSingleton<IOpsRotaPlusEscalationSteps>(steps);
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(static builder => builder
			.AddAnnotatedStepsFromInterface<IOpsRotaPlusEscalationSteps>()
			.AddAnnotatedWorkflowsFrom(typeof(EscalationWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(RepairWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(BrokenRepairWorkflow)));
		services.AddWorkflowClient();

		EscalationHost host = new(services.BuildServiceProvider(), clock, limit);
		WorkflowWorker worker = host._provider.GetRequiredService<WorkflowWorker>();

		// The registered worker does not take the TimeProvider of the container, only the store does. Without this the
		// workflow time stays on the system clock and every timer armed after the clock moved is due at once.
		SetTimeProvider(worker, clock);
		await worker.StartAsync(limit.Token).ConfigureAwait(false);

		EscalationInputV1 input = new(FakeEscalationSteps.AlertId, RunNumber, 1, FakeEscalationSteps.GroupId, repeats, watch ? EscalationModeV1.Watch : EscalationModeV1.Escalate, maxReassignments, deliveryCheckAfter);
		WorkflowInstanceId started = await host.Client.StartWorkflowAsync(InstanceId, EscalationNames.WORKFLOW, EscalationNames.VERSION, input, limit.Token)
			.ConfigureAwait(false);
		host._executionId = started.ExecutionId!;
		return host;
	}

	/// <summary>Waits until the run waits for a level delay, and checks how long that is.</summary>
	/// <param name="number">Which level wait of the run it is, starting at one.</param>
	/// <param name="delay">The delay the run has to wait.</param>
	/// <returns>A task that completes when the timer is recorded.</returns>
	public async Task ExpectLevelTimerAsync(int number, TimeSpan delay)
	{
		List<TimeSpan> timers = [];

		await WaitForAsync(async () =>
		{
			timers = await LevelTimersAsync().ConfigureAwait(false);
			return timers.Count >= number;
		}, $"level wait {number}").ConfigureAwait(false);

		Assert.InRange(timers[number - 1], delay - TimeSpan.FromSeconds(1), delay + TimeSpan.FromSeconds(1));
	}

	/// <summary>Moves the clock past a delay that the run is waiting for.</summary>
	/// <param name="delay">The delay.</param>
	public void Elapse(TimeSpan delay) => _clock.Advance(delay + TimeSpan.FromSeconds(1));

	/// <summary>Moves the clock on until the run has ended, past whatever it waits for.</summary>
	/// <returns>A task that returns the result of the run.</returns>
	public async Task<EscalationResultV1> ElapseToTheEndAsync()
	{
		long started = TimeProvider.System.GetTimestamp();

		while ((await Client.GetStateAsync(InstanceId, _executionId, _limit.Token).ConfigureAwait(false))?.Status is WorkflowStatus.Pending or WorkflowStatus.Running)
		{
			Assert.True(TimeProvider.System.GetElapsedTime(started) < _patience, "Timed out waiting for the run to end.");
			_clock.Advance(TimeSpan.FromMinutes(1));
			await Task.Delay(TimeSpan.FromMilliseconds(100), _limit.Token).ConfigureAwait(false);
		}

		return await CompleteAsync().ConfigureAwait(false);
	}

	/// <summary>Gets what history recorded, for the run or for another instance of the host.</summary>
	/// <param name="instanceId">The other instance, or <see langword="null"/> for the run.</param>
	/// <returns>A task that returns the recorded events as JSON.</returns>
	public async Task<IReadOnlyList<string>> HistoryAsync(string? instanceId = null)
	{
		WorkflowSnapshot? state = await Client.GetStateAsync(instanceId ?? InstanceId, executionId: null, _limit.Token).ConfigureAwait(false);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _provider.GetRequiredService<IWorkflowStore>()
			.GetHistoryEventsAsync(instanceId ?? InstanceId, state!.Instance.ExecutionId!, _limit.Token)
			.ConfigureAwait(false);

		return [.. history.Select(entry => entry.Payload)];
	}

	/// <summary>Waits until a condition on what the steps saw holds.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	public Task WaitForAsync(Func<bool> condition, string what) => WaitForAsync(() => Task.FromResult(condition()), what);

	/// <summary>Gets the state of the latest execution of the run, which a run that continued as new has changed.</summary>
	public Task<WorkflowSnapshot?> LatestAsync() => Client.GetStateAsync(InstanceId, executionId: null, _limit.Token);

	/// <summary>Waits for the latest execution of the run to end.</summary>
	/// <returns>A task that returns the result of the run.</returns>
	public Task<EscalationResultV1> CompleteLatestAsync()
	{
		_executionId = null!;
		return CompleteAsync();
	}

	/// <summary>Gets the execution the run started with.</summary>
	public string FirstExecutionId => _executionId;

	public Task RaiseAsync(AlertActionKindV1 kind)
		=> Client.RaiseEventAsync(InstanceId, EscalationNames.ALERT_ACTION_EVENT, new AlertActionV1(kind), _limit.Token);

	public async Task<EscalationResultV1> CompleteAsync()
	{
		WorkflowSnapshot? state = await Client.WaitForCompletionAsync(InstanceId, _executionId, _patience, _limit.Token).ConfigureAwait(false);

		Assert.NotNull(state);
		Assert.True(state.Status == WorkflowStatus.Completed, $"The run ended {state.Status}.");
		return (EscalationResultV1)JsonPayloadSerializer.Default.Deserialize(state.Output, typeof(EscalationResultV1))!;
	}

	public async ValueTask DisposeAsync()
	{
		await _provider.GetRequiredService<WorkflowWorker>().StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
		_limit.Dispose();
	}

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TimeProvider")]
	internal static extern void SetTimeProvider(WorkflowWorker worker, TimeProvider timeProvider);

	// A wait is measured from the start of the turn that armed it, which is the workflow time. The timestamp of the timer
	// record itself comes from the system clock.
	private async Task<List<TimeSpan>> LevelTimersAsync()
	{
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _provider.GetRequiredService<IWorkflowStore>()
			.GetHistoryEventsAsync(InstanceId, _executionId, _limit.Token)
			.ConfigureAwait(false);
		List<TimeSpan> delays = [];
		DateTime turnStarted = default;

		foreach (WorkflowHistoryEnvelope entry in history)
		{
			switch (JsonPayloadSerializer.Default.Deserialize(entry.Payload, typeof(WorkflowEvent)))
			{
				case TurnStartedRecord turn:
					turnStarted = turn.Timestamp;
					break;
				case TimerCreatedRecord { RetryAttempt: null, IsExecutionDeadline: false } timer when timer.FireAt - turnStarted >= _shortestLevelDelay:
					delays.Add(timer.FireAt - turnStarted);
					break;
			}
		}

		return delays;
	}

	// A run that has already ended cannot reach the condition, so it fails the test at once.
	private async Task WaitForAsync(Func<Task<bool>> condition, string what)
	{
		long started = TimeProvider.System.GetTimestamp();

		while (!await condition().ConfigureAwait(false))
		{
			WorkflowSnapshot? state = await Client.GetStateAsync(InstanceId, _executionId, _limit.Token).ConfigureAwait(false);

			if (state?.Status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated && !await condition().ConfigureAwait(false))
			{
				Assert.Fail($"The run ended {state.Status} while the test waited for {what}.");
			}

			Assert.True(TimeProvider.System.GetElapsedTime(started) < _patience, $"Timed out waiting for {what}.");
			await Task.Delay(TimeSpan.FromMilliseconds(20), _limit.Token).ConfigureAwait(false);
		}
	}
}

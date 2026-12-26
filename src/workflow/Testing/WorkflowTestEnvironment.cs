// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Testing.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Testing;

/// <summary>Runs workflows on the real engine over an in-memory store.</summary>
/// <remarks>
/// <para>
/// The environment has a service provider of its own with a worker, a <see cref="WorkflowClient"/> and the in-memory
/// store, and a clock that reads the system time plus an offset. Its timers stay real, so the engine polls and renews
/// leases as in production.
/// </para>
/// <para>Use one environment per test and dispose it, which stops the worker.</para>
/// </remarks>
public sealed partial class WorkflowTestEnvironment : IAsyncDisposable
{
	private const string HUB_NAME = "test";

	// How often a wait looks again. Two looks in a row have to find nothing to do before it counts.
	private static readonly TimeSpan _lookInterval = TimeSpan.FromMilliseconds(5);

	// Keeps the engine quick to look again after a failed turn, and disposal quick when a step does not return.
	private static readonly TimeSpan _maxBackoff = TimeSpan.FromMilliseconds(50);
	private static readonly TimeSpan _gracefulStopTimeout = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan _schedulePollInterval = TimeSpan.FromMilliseconds(10);

	private readonly ServiceProvider _provider;
	private readonly SkewedClock _clock;
	private readonly InMemoryWorkflowStore _store;
	private readonly ConcurrentQueue<StepCall> _stepCalls;
	private readonly IReadOnlyList<IHostedService> _hostedServices;
	private readonly TimeSpan _realTimeout;
	private readonly bool _autoSkip;
	private readonly bool _countsSchedules;
	private readonly bool _countsApprovalNotices;
	private readonly bool _countsEntities;
	private int _disposed;

	private WorkflowTestEnvironment(
		ServiceProvider provider,
		SkewedClock clock,
		IReadOnlyList<IHostedService> hostedServices,
		ConcurrentQueue<StepCall> stepCalls,
		WorkflowTestEnvironmentOptions options)
	{
		_stepCalls = stepCalls;
		_provider = provider;
		_clock = clock;
		_hostedServices = hostedServices;
		_realTimeout = options.RealTimeout;
		_autoSkip = options.AutoSkip;
		_store = provider.GetRequiredService<IWorkflowStore>() as InMemoryWorkflowStore
			?? throw new InvalidOperationException("The test environment runs on its own in-memory store: do not register another IWorkflowStore.");
		Client = provider.GetRequiredService<WorkflowClient>();

		// Schedules fire only while AdvanceAsync moves the clock, and the scheduler looks often enough to be waited for.
		_store.SchedulesHeld = true;
		foreach (WorkflowSchedulerHostedService scheduler in hostedServices.OfType<WorkflowSchedulerHostedService>())
		{
			scheduler.Options.PollInterval = _schedulePollInterval;
			_countsSchedules = true;
		}

		// What nothing in this process would ever take does not count as work, so it cannot hold back the clock.
		_countsApprovalNotices = hostedServices.OfType<WorkflowApprovalGateHostedService>().Any();
		_countsEntities = Worker.RegisteredEntityNames.Count > 0;
	}

	/// <summary>Gets the client of the environment, which starts workflows, raises events and decides approvals.</summary>
	/// <value>The client over the in-memory store.</value>
	public WorkflowClient Client { get; }

	/// <summary>Gets the services of the environment.</summary>
	/// <value>The root service provider, with everything <see cref="WorkflowTestEnvironmentOptions.ConfigureServices"/> added.</value>
	public IServiceProvider Services => _provider;

	/// <summary>Gets the runs of steps so far, of fakes and of real steps, in the order they started.</summary>
	/// <value>A copy of the list at the time of the call, with one entry for each attempt of a retried step.</value>
	public IReadOnlyList<StepCall> StepCalls => [.. _stepCalls];

	/// <summary>Gets the time of the clock of the environment, which the engine and the steps read.</summary>
	/// <value>The current time of the environment, in UTC.</value>
	public DateTimeOffset UtcNow => _clock.GetUtcNow();

	/// <summary>Starts an environment with a worker that runs the registered workflows and steps.</summary>
	/// <param name="register">Registers the workflows, steps and entities, as for a worker.</param>
	/// <param name="options">How the environment runs, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the started environment.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="register"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the real-time limit of <paramref name="options"/> is not positive.</exception>
	public static async Task<WorkflowTestEnvironment> StartAsync(
		Action<IWorkflowWorkerBuilder> register,
		WorkflowTestEnvironmentOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(register);
		options ??= new WorkflowTestEnvironmentOptions();
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.RealTimeout, TimeSpan.Zero, nameof(options));

		SkewedClock clock = new(options.StartTime);
		ConcurrentQueue<StepCall> stepCalls = new();
		ServiceCollection services = new();
		services.AddLogging();
		services.AddInMemoryWorkflowStore(static store => store.HubName = HUB_NAME);
		services.AddWorkflowClient();
		services.AddWorkflowWorker(
			builder =>
			{
				// First, so that a call is recorded even when a middleware of the test answers in place of the step.
				builder.AddStepDispatcherMiddleware((context, next) => Record(stepCalls, context, next));
				register(builder);
			},
			configureOptions: static worker =>
			{
				worker.MaxBackoff = _maxBackoff;
				worker.GracefulStopTimeout = _gracefulStopTimeout;
			});
		options.ConfigureServices?.Invoke(services);

		// Registered last, so that the worker, the client, the store and the steps all read this clock.
		services.AddSingleton<TimeProvider>(clock);

		ServiceProvider provider = services.BuildServiceProvider();
		List<IHostedService> started = [];
		try
		{
			provider.GetService<IStartupValidator>()?.Validate();
			IHostedService[] hostedServices = [.. provider.GetServices<IHostedService>()];
			WorkflowTestEnvironment environment = new(provider, clock, hostedServices, stepCalls, options);
			foreach (IHostedService hostedService in hostedServices)
			{
				await hostedService.StartAsync(cancellationToken).ConfigureAwait(false);
				started.Add(hostedService);
			}

			return environment;
		}
		catch
		{
			await StopAsync(started).ConfigureAwait(false);
			await provider.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Starts a workflow, waits for it to finish and returns its result.</summary>
	/// <typeparam name="TResult">The type of the result.</typeparam>
	/// <param name="name">The registered name of the workflow.</param>
	/// <param name="version">The registered version, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The input of the workflow, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the workflow, or the default value when it returned none.</returns>
	/// <exception cref="WorkflowTestException">Thrown when the workflow does not complete, or does not finish within the real-time limit.</exception>
	public async Task<TResult?> RunAsync<TResult>(string name, string? version, object? input, CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();
		WorkflowInstanceId instance = await Client.StartWorkflowAsync(name, version, input, cancellationToken).ConfigureAwait(false);
		WorkflowSnapshot state = await WaitForCompletionAsync(instance.InstanceId, cancellationToken).ConfigureAwait(false);
		if (state.Status != WorkflowStatus.Completed)
		{
			string failure = state.FailureDetails is { } details ? $": {details.ErrorType}: {details.ErrorMessage}" : ".";
			throw new WorkflowTestException($"Workflow '{name}' (instance '{instance.InstanceId}') ended as {state.Status}{failure}");
		}

		IPayloadSerializer serializer = _provider.GetRequiredService<IPayloadSerializer>();
		return (TResult?)serializer.Deserialize(state.Output, typeof(TResult));
	}

	/// <summary>Takes the history of the current execution of an instance.</summary>
	/// <param name="instanceId">The instance.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the history, which a <see cref="WorkflowReplayer"/> takes.</returns>
	/// <remarks>The history of an instance that still runs is what it has done up to now.</remarks>
	/// <exception cref="ArgumentException">Thrown when <paramref name="instanceId"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="WorkflowTestException">Thrown when there is no such instance.</exception>
	public async Task<WorkflowHistory> ExportHistoryAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ThrowIfDisposed();
		WorkflowSnapshot state = await Client.GetStateAsync(instanceId, cancellationToken: cancellationToken).ConfigureAwait(false)
			?? throw new WorkflowTestException($"No instance '{instanceId}' exists.");
		return await WorkflowHistory.FromStoreAsync(_store, instanceId, state.Instance.ExecutionId!, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stops the worker and the other hosted services and disposes the services.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when everything has stopped.</returns>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		try
		{
			await StopAsync(_hostedServices).ConfigureAwait(false);
		}
		finally
		{
			await _provider.DisposeAsync().ConfigureAwait(false);
		}
	}

	// Resolved when needed, so that the provider stays the only owner that disposes it.
	private WorkflowWorker Worker => _provider.GetRequiredService<WorkflowWorker>();

	private static Task Record(ConcurrentQueue<StepCall> calls, DispatchContext context, Func<Task> next)
	{
		// The step dispatcher sets both before the first middleware runs.
		StepScheduledRecord step = context.GetProperty<StepScheduledRecord>()!;
		StepWorkItem work = context.GetProperty<StepWorkItem>()!;
		calls.Enqueue(new StepCall(step.Name, step.Version, step.Input, work.Message.Instance.InstanceId));
		return next();
	}

	// In reverse order of starting, as a host does.
	private static async Task StopAsync(IReadOnlyList<IHostedService> hostedServices)
	{
		using CancellationTokenSource timeout = new(_stopTimeout);
		for (int index = hostedServices.Count - 1; index >= 0; index--)
		{
			await hostedServices[index].StopAsync(timeout.Token).ConfigureAwait(false);
		}
	}

	private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
}

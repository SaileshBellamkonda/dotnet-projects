// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves that a start failing after every dispatcher came up leaves nothing running.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowWorkerLateStartFailureTests
{
	private static readonly TimeSpan _refreshInterval = TimeSpan.FromMinutes(17);

	/// <summary>Verifies that the dispatchers and the metrics loop stop when preparing the registry entry throws, and that the worker can start again.</summary>
	[Fact]
	public async Task StartAsync_FailingAfterTheDispatchersStarted_StopsEverythingAndCanBeTriedAgain()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		SwitchableSchemas schemas = new() { Fails = true };
		TimerCountingTimeProvider time = new(_refreshInterval);
		WorkflowWorker worker = new(new ScriptedWorkflowStore())
		{
			TimeProvider = time,
			CollectInstanceCountMetrics = true,
			InstanceCountRefreshInterval = _refreshInterval,
			CaptureLogs = false,
			WorkerRegistry = new SilentRegistry(),
			InputSchemas = schemas,
		};
		await using (worker.ConfigureAwait(true))
		{
			worker.AddWorkflows(new InstanceFactory<WorkflowDefinition>("Order", version: null, _ => null!));
			worker.AddEntity(new InstanceFactory<EntityDefinition>("Counter", version: null, _ => null!));

			InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.StartAsync(cancellationToken)).ConfigureAwait(true);

			Assert.Equal(SwitchableSchemas.FAILURE, thrown.Message);
			Assert.False(worker.IsRunning);
			Assert.False(worker.CurrentWorkflowDispatcher!.IsRunning);
			Assert.False(worker.CurrentEntityDispatcher!.IsRunning);
			Assert.False(worker.CurrentStepDispatcher!.IsRunning);
			Assert.Equal(0, time.LiveTimers);

			schemas.Fails = false;
			await worker.StartAsync(cancellationToken).ConfigureAwait(true);

			Assert.True(worker.CurrentWorkflowDispatcher.IsRunning);
			Assert.True(worker.CurrentStepDispatcher.IsRunning);
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		}
	}

	/// <summary>Verifies that a dispatcher that cannot be stopped while a failed start unwinds is the one the warning names.</summary>
	/// <param name="broken">Which of the three dispatchers fails to stop.</param>
	[Theory]
	[InlineData("workflow")]
	[InlineData("entity")]
	[InlineData("step")]
	public async Task StartAsync_WhenADispatcherCannotBeStoppedWhileUnwinding_LogsWhichOne(string broken)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		SwitchableSchemas schemas = new() { Fails = true };
		WarningLogger logger = new();
		WorkflowWorker worker = new(new ScriptedWorkflowStore())
		{
			Logger = logger,
			CaptureLogs = false,
			WorkerRegistry = new SilentRegistry(),
			InputSchemas = schemas,
		};

		// Runs after every dispatcher has started and just before the start fails: a disposed dispatcher refuses to stop.
		schemas.BeforeFailing = () =>
		{
			IDisposable dispatcher = broken switch
			{
				"workflow" => worker.CurrentWorkflowDispatcher!,
				"entity" => worker.CurrentEntityDispatcher!,
				_ => worker.CurrentStepDispatcher!,
			};
			dispatcher.Dispose();
		};

		await using (worker.ConfigureAwait(true))
		{
			worker.AddWorkflows(new InstanceFactory<WorkflowDefinition>("Order", version: null, _ => null!));
			worker.AddEntity(new InstanceFactory<EntityDefinition>("Counter", version: null, _ => null!));

			await Assert.ThrowsAsync<InvalidOperationException>(() => worker.StartAsync(cancellationToken)).ConfigureAwait(true);

			string warning = Assert.Single(logger.Warnings);
			Assert.Equal($"Workflow worker could not stop the {broken} dispatcher while unwinding a failed start.", warning);
		}
	}

	private sealed class WarningLogger : ILogger
	{
		private readonly Lock _gate = new();
		private readonly List<string> _warnings = [];

		public IReadOnlyList<string> Warnings
		{
			get
			{
				lock (_gate)
				{
					return [.. _warnings];
				}
			}
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel != LogLevel.Warning)
			{
				return;
			}

			lock (_gate)
			{
				_warnings.Add(formatter(state, exception));
			}
		}
	}

	private sealed class SwitchableSchemas : IReadOnlyDictionary<(WorkflowDefinitionKind Kind, string Name, string Version), string?>
	{
		public const string FAILURE = "The schema could not be read.";

		public bool Fails { get; set; }

		public Action? BeforeFailing { get; set; }

		public int Count => 0;

		public IEnumerable<(WorkflowDefinitionKind Kind, string Name, string Version)> Keys => [];

		public IEnumerable<string?> Values => [];

		public string? this[(WorkflowDefinitionKind Kind, string Name, string Version) key] => throw new KeyNotFoundException();

		public bool ContainsKey((WorkflowDefinitionKind Kind, string Name, string Version) key) => false;

		public bool TryGetValue((WorkflowDefinitionKind Kind, string Name, string Version) key, out string? value)
		{
			value = null;
			if (!Fails)
			{
				return false;
			}

			BeforeFailing?.Invoke();
			throw new InvalidOperationException(FAILURE);
		}

		public IEnumerator<KeyValuePair<(WorkflowDefinitionKind Kind, string Name, string Version), string?>> GetEnumerator()
			=> Enumerable.Empty<KeyValuePair<(WorkflowDefinitionKind Kind, string Name, string Version), string?>>().GetEnumerator();

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	/// <summary>The system clock, counting the timers of one due time that were made and not yet disposed.</summary>
	private sealed class TimerCountingTimeProvider(TimeSpan watched) : TimeProvider
	{
		private int _liveTimers;

		public int LiveTimers => Volatile.Read(ref _liveTimers);

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			ITimer timer = System.CreateTimer(callback, state, dueTime, period);
			if (dueTime != watched)
			{
				return timer;
			}

			Interlocked.Increment(ref _liveTimers);
			return new CountedTimer(timer, () => Interlocked.Decrement(ref _liveTimers));
		}
	}

	private sealed class CountedTimer(ITimer inner, Action disposed) : ITimer
	{
		private int _disposed;

		public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(dueTime, period);

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				disposed();
			}

			inner.Dispose();
		}

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}

	private sealed class SilentRegistry : IWorkflowWorkerRegistry
	{
		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.FromResult(true);

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>([]);
	}
}

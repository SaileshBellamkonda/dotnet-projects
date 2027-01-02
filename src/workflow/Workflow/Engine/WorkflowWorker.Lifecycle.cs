// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowWorker
{
	/// <summary>Closes registration and starts both dispatchers.</summary>
	/// <param name="cancellationToken">A token observed while each dispatcher starts.</param>
	/// <returns>A task that completes once both dispatchers are running.</returns>
	/// <exception cref="ObjectDisposedException">This worker has been disposed.</exception>
	/// <exception cref="InvalidOperationException">This worker is already started, or a dispatcher factory returned <see langword="null"/>.</exception>
	/// <remarks>
	/// Steps come up first and, in <see cref="StopAsync"/>, go down last. A workflow turn cannot make progress
	/// until the steps it is waiting on complete, whereas a step never needs the workflow dispatcher running to
	/// finish its own work, so the step dispatcher is the one that should already be draining when workflows
	/// start, and the one still draining when they stop.
	/// <para>
	/// If the workflow dispatcher fails to start, the step dispatcher is stopped again and this worker rolls back
	/// to not-started rather than latching half-up: a worker that kept claiming step work while no workflow
	/// dispatcher was running would consume leases and produce responses nothing would ever act on.
	/// </para>
	/// <para>
	/// The same holds for a failure after every dispatcher is up, while the instance-count loop or the registry
	/// publisher is set up: all of them are stopped, and the failure is rethrown.
	/// </para>
	/// </remarks>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		lock (_lifecycle)
		{
			if (_started)
			{
				throw new InvalidOperationException("This workflow worker has already been started.");
			}

			_started = true;
			_registrationsClosed = true;
		}

		try
		{
			// Before any dispatcher, so that a worker never claims work without the limits it declares.
			if (_store is not null)
			{
				await LimitDeclarations.ApplyAsync(_store, cancellationToken).ConfigureAwait(false);
			}

			CurrentStepDispatcher ??= BuildStepDispatcher();
			CurrentEntityDispatcher ??= BuildEntityDispatcher();
			CurrentWorkflowDispatcher ??= BuildWorkflowDispatcher();

			await CurrentStepDispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if (CurrentEntityDispatcher is not null)
				{
					await CurrentEntityDispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
				}

				await CurrentWorkflowDispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				await StopQuietlyAsync(CurrentEntityDispatcher).ConfigureAwait(false);
				await StopQuietlyAsync(CurrentStepDispatcher).ConfigureAwait(false);
				throw;
			}

			try
			{
				if (CollectInstanceCountMetrics && _stateStoreForMetrics is not null)
				{
					_instanceCountRefreshCancellation = new CancellationTokenSource();
					_instanceCountRefreshLoop = Task.Run(
						() => RunInstanceCountRefreshLoopAsync(_stateStoreForMetrics, _instanceCountRefreshCancellation.Token),
						CancellationToken.None);
				}

				if (_store is not null)
				{
					_limitBackstop = new WorkflowLimitBackstopHostedService(_store, TimeProvider, Logger) { Meter = Meter };
					await _limitBackstop.StartAsync(cancellationToken).ConfigureAwait(false);
				}

				// Last, so that a start that fails never lists a worker that is not dispatching.
				if (PublishRegistry && WorkerRegistry is { } registry)
				{
					_registryPublisher = new WorkerRegistryPublisher(registry, DescribeRegistration(), TimeProvider, Logger, StepCatalogSources);
					_registryPublisher.Start();
				}
			}
			catch
			{
				_registryPublisher?.Dispose();
				_registryPublisher = null;
				await StopLimitBackstopAsync(cancellationToken).ConfigureAwait(false);
				await StopInstanceCountRefreshLoopQuietlyAsync().ConfigureAwait(false);
				await StopQuietlyAsync(CurrentWorkflowDispatcher).ConfigureAwait(false);
				await StopQuietlyAsync(CurrentEntityDispatcher).ConfigureAwait(false);
				await StopQuietlyAsync(CurrentStepDispatcher).ConfigureAwait(false);
				throw;
			}
		}
		catch
		{
			lock (_lifecycle)
			{
				_started = false;
			}

			throw;
		}
	}

	/// <summary>Stops both dispatchers.</summary>
	/// <param name="forced"><see langword="true"/> to stop without waiting for in-flight work to drain; otherwise <see langword="false"/>.</param>
	/// <param name="cancellationToken">A token observed while each dispatcher stops.</param>
	/// <returns>A task that completes once both dispatchers have stopped.</returns>
	/// <exception cref="ObjectDisposedException">This worker has been disposed.</exception>
	/// <remarks>
	/// A no-op if this worker was never started or has already been stopped; in particular it does not construct
	/// dispatchers it never started. Workflows stop before steps, the reverse of <see cref="StartAsync"/>; the
	/// step dispatcher is stopped even if stopping the workflow dispatcher throws.
	/// <para>
	/// If stopping throws (a cancelled <paramref name="cancellationToken"/> being the realistic path), this
	/// worker reverts to <em>started</em> rather than reporting a stop that did not happen. Retrying the stop is
	/// then the correct next move, and is safe: stopping an already-stopped dispatcher is a no-op. Without the
	/// revert the two states silently desynchronize, because a dispatcher that is still running accepts a later
	/// <see cref="StartAsync"/> as a no-op rather than rejecting it, so the worker would report a successful
	/// restart of something that never stopped.
	/// </para>
	/// </remarks>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		lock (_lifecycle)
		{
			if (!_started)
			{
				return;
			}

			_started = false;
		}

		try
		{
			try
			{
				if (CurrentWorkflowDispatcher is not null)
				{
					await CurrentWorkflowDispatcher.StopAsync(forced, cancellationToken).ConfigureAwait(false);
				}
			}
			finally
			{
				try
				{
					if (CurrentEntityDispatcher is not null)
					{
						await CurrentEntityDispatcher.StopAsync(forced, cancellationToken).ConfigureAwait(false);
					}
				}
				finally
				{
					if (CurrentStepDispatcher is not null)
					{
						await CurrentStepDispatcher.StopAsync(forced, cancellationToken).ConfigureAwait(false);
					}
				}
			}
		}
		catch
		{
			lock (_lifecycle)
			{
				_started = true;
			}

			throw;
		}

		// Deliberately outside the try/catch above: this loop is a metrics side-channel, not part of dispatch
		// correctness, so it must never trigger the "still started" rollback that a real dispatcher-stop failure
		// does. A failure here is logged and swallowed instead.
		await StopInstanceCountRefreshLoopQuietlyAsync().ConfigureAwait(false);
		await StopLimitBackstopAsync(cancellationToken).ConfigureAwait(false);

		// A side channel too: stopping the publisher never throws.
		if (_registryPublisher is { } publisher)
		{
			_registryPublisher = null;
			await publisher.StopAsync(cancellationToken).ConfigureAwait(false);
			publisher.Dispose();
		}

		if (!forced)
		{
			await FlushLogsQuietlyAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// Stopping a background service does not throw, also when the token is cancelled.
	private async Task StopLimitBackstopAsync(CancellationToken cancellationToken)
	{
		if (_limitBackstop is { } backstop)
		{
			_limitBackstop = null;
			await backstop.StopAsync(cancellationToken).ConfigureAwait(false);
			backstop.Dispose();
		}
	}

	/// <summary>Builds what this worker's own registrations publish: its workflows, entities and steps, before they are cut to what a registry accepts.</summary>
	private WorkflowWorkerRegistration DescribeRegistration()
	{
		List<WorkflowDefinitionDescriptor> definitions =
		[
			.. _workflows.Keys.Select(key => Describe(WorkflowDefinitionKind.Workflow, key.Name, key.Version)),
			.. _entities.Keys.Select(key => Describe(WorkflowDefinitionKind.Entity, key.Name, key.Version)),
		];

		return new WorkflowWorkerRegistration
		{
			WorkerId = WorkerId,
			HeartbeatInterval = HeartbeatInterval,
			Definitions = definitions,
			Steps = StepDescriptors,
		};
	}

	private WorkflowDefinitionDescriptor Describe(WorkflowDefinitionKind kind, string name, string version)
	{
		WorkflowDefinitionDescriptor details = DefinitionDetails.GetValueOrDefault((kind, name, version))
			?? new WorkflowDefinitionDescriptor { Kind = kind, Name = name };

		return details with
		{
			Name = name,
			Version = version.Length == 0 ? null : version,
			InputSchema = InputSchemas.GetValueOrDefault((kind, name, version)),
		};
	}

	/// <summary>Builds an id for one worker: the host name and process id, and enough of a random id to tell two workers of one process apart.</summary>
	internal static string NewWorkerId()
	{
		string host = Environment.MachineName;
		string suffix = Guid.NewGuid().ToString("N")[..8];
		return string.Create(CultureInfo.InvariantCulture, $"{(host.Length > 200 ? host[..200] : host)}:{Environment.ProcessId}:{suffix}");
	}

	/// <summary>Gives the log entries still queued a short while to reach the store.</summary>
	/// <remarks>A side channel like the instance-count loop: what does not make it in time is left behind, never reported as a failed stop.</remarks>
	private async Task FlushLogsQuietlyAsync(CancellationToken cancellationToken)
	{
		if (_logWriter is not { } writer)
		{
			return;
		}

		using CancellationTokenSource bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bounded.CancelAfter(_logFlushTimeout);
		try
		{
			await writer.FlushAsync(bounded.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
		}
	}

	/// <summary>Gets the writer both dispatchers share, or <see langword="null"/> when logs are not kept.</summary>
	private WorkflowLogWriter? GetLogWriter()
		=> CaptureLogs && _logStore is { } store
			? _logWriter ??= new WorkflowLogWriter(store, MaxLogEntryBytes, MaxLogEntriesPerExecution, Logger)
			: null;

	/// <summary>Stops both dispatchers gracefully, then disposes them.</summary>
	/// <returns>A task that completes once in-flight work has drained and both dispatchers are disposed.</returns>
	/// <remarks>
	/// The disposal path to prefer. A failure while stopping does not prevent disposal; the dispatchers are
	/// released either way, since leaking them to preserve an exception nobody can act on trades a recoverable
	/// problem for an unrecoverable one.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		try
		{
			await StopAsync(forced: false).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerStopFailedDuringDispose(Logger, exception);
		}

		Dispose();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Does <strong>not</strong> drain: in-flight work is abandoned and later redelivered. Prefer
	/// <see cref="DisposeAsync"/>, or call <see cref="StopAsync"/> first; a synchronous dispose has nowhere to
	/// await a graceful stop, and blocking on one here would risk deadlocking the caller's context.
	/// </remarks>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		// Cancel-only, not awaited, for the same reason the dispatchers below aren't drained: this synchronous
		// path has nowhere to await, and StopAsync (which does await the loop) is the documented alternative.
		_instanceCountRefreshCancellation?.Cancel();
		_registryPublisher?.Dispose();
		_limitBackstop?.Dispose();
		CurrentWorkflowDispatcher?.Dispose();
		CurrentEntityDispatcher?.Dispose();
		CurrentStepDispatcher?.Dispose();
		_logWriter?.Complete();
		GC.SuppressFinalize(this);
	}

	private void ThrowIfRegistrationsClosed()
	{
		if (_registrationsClosed)
		{
			throw new InvalidOperationException(
				"This workflow worker has already been started; workflows, steps and middleware must all be registered before the first StartAsync call.");
		}
	}

	/// <summary>Refreshes <see cref="EngineMetrics.UpdateInstanceCounts"/> on <see cref="InstanceCountRefreshInterval"/> until cancelled.</summary>
	private async Task RunInstanceCountRefreshLoopAsync(IWorkflowStateStore store, CancellationToken cancellationToken)
	{
		EngineMetrics metrics = EngineMetrics.For(Meter);

		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				await Task.Delay(InstanceCountRefreshInterval, TimeProvider, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}

			if (cancellationToken.IsCancellationRequested)
			{
				return;
			}

			try
			{
				// Hidden instances are counted too: a hidden sub-workflow is live work a worker carries.
				WorkflowCountResult result = await store.CountAsync(new WorkflowQuery { IncludeHidden = true }, cancellationToken).ConfigureAwait(false);
				metrics.UpdateInstanceCounts(result.CountsByStatus);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
			{
				EngineLog.InstanceCountRefreshFailed(Logger, exception);
			}
		}
	}

	/// <summary>Cancels and awaits the instance-count refresh loop, if one is running; failures are logged, never thrown.</summary>
	private async Task StopInstanceCountRefreshLoopQuietlyAsync()
	{
		if (_instanceCountRefreshCancellation is null || _instanceCountRefreshLoop is null)
		{
			return;
		}

		try
		{
			await _instanceCountRefreshCancellation.CancelAsync().ConfigureAwait(false);
			await _instanceCountRefreshLoop.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.InstanceCountRefreshFailed(Logger, exception);
		}
		finally
		{
			_instanceCountRefreshCancellation.Dispose();
			_instanceCountRefreshCancellation = null;
			_instanceCountRefreshLoop = null;
		}
	}
}

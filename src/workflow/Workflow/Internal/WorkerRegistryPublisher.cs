// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Keeps one worker in the worker registry while it runs: registers it, sends a heartbeat every interval, registers it
/// again when the registry no longer knows it or the catalogue sources list other steps, and removes it on the way out.
/// </summary>
/// <remarks>
/// Best-effort throughout: a call that fails is logged and tried again at the next interval, and nothing it does reaches
/// the dispatchers. A failure is logged once, and not again until a call has succeeded. The sources are read before each
/// registration or heartbeat; one that fails, or takes longer than a heartbeat interval, keeps what it last listed. What
/// the registry cannot keep is logged once for each list published.
/// </remarks>
/// <param name="registry">The registry to publish to.</param>
/// <param name="registration">What the worker's own registrations publish, not yet cut to what a registry accepts.</param>
/// <param name="timeProvider">Drives the interval between heartbeats.</param>
/// <param name="logger">Where failures are logged.</param>
/// <param name="sources">The reads of the catalogue sources, whose steps are published after the registered ones.</param>
internal sealed class WorkerRegistryPublisher(
	IWorkflowWorkerRegistry registry,
	WorkflowWorkerRegistration registration,
	TimeProvider timeProvider,
	ILogger logger,
	IReadOnlyList<Func<CancellationToken, Task<IReadOnlyList<WorkflowStepDescriptor>>>> sources) : IDisposable
{
	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	private readonly CancellationTokenSource _cancellation = new();
	private readonly Source[] _sources = [.. sources.Select(static read => new Source(read))];

	// What is registered, and the steps it was cut from, so that a heartbeat sees whether the sources list something else.
	private WorkflowWorkerRegistration _publication = Fit(registration, logger);
	private IReadOnlyList<WorkflowStepDescriptor> _listed = registration.Steps;
	private Task? _loop;
	private bool _disposed;

	/// <summary>Starts publishing in the background.</summary>
	public void Start()
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		CancellationToken token = _cancellation.Token;
		_loop ??= Task.Run(() => RunAsync(token), CancellationToken.None);
	}

	/// <summary>Stops the heartbeats and removes the worker from the registry.</summary>
	/// <param name="cancellationToken">A token that cuts the removal short.</param>
	/// <returns>A task that completes once the worker is removed, or once removing it has been given up.</returns>
	/// <remarks>
	/// Never throws, and waits at most a few seconds: a worker that cannot be removed is listed as stale until the
	/// registry reclaims it.
	/// </remarks>
	public async Task StopAsync(CancellationToken cancellationToken = default)
	{
		if (_disposed)
		{
			return;
		}

		using CancellationTokenSource bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bounded.CancelAfter(_stopTimeout);
		try
		{
			await _cancellation.CancelAsync().ConfigureAwait(false);
			if (_loop is { } loop)
			{
				await loop.WaitAsync(bounded.Token).ConfigureAwait(false);
			}

			await registry.RemoveWorkerAsync(registration.WorkerId, bounded.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerRegistryRemovalFailed(logger, registration.WorkerId, exception);
		}
	}

	/// <summary>Stops the heartbeats without removing the worker.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_cancellation.Cancel();
		_cancellation.Dispose();
	}

	private async Task RunAsync(CancellationToken cancellationToken)
	{
		bool registered = false;
		bool failing = false;
		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				if (_sources.Length > 0 && await RefreshAsync(cancellationToken).ConfigureAwait(false))
				{
					registered = false;
				}

				if (!registered || !await registry.HeartbeatWorkerAsync(registration.WorkerId, cancellationToken).ConfigureAwait(false))
				{
					await registry.RegisterWorkerAsync(_publication, cancellationToken).ConfigureAwait(false);
				}

				registered = true;
				failing = false;
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				return;
			}
			catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
			{
				if (!failing)
				{
					failing = true;
					EngineLog.WorkerRegistryPublishFailed(logger, registration.WorkerId, exception);
				}
			}

			try
			{
				await Task.Delay(registration.HeartbeatInterval, timeProvider, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}
	}

	/// <summary>Cuts a registration to what a registry accepts, and reports what that leaves out.</summary>
	private static WorkflowWorkerRegistration Fit(WorkflowWorkerRegistration built, ILogger logger)
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(built);
		if (RegistryOmissions.Describe(built, fitted) is { } leftOut)
		{
			EngineLog.WorkerRegistryEntriesDropped(logger, leftOut);
		}

		return fitted;
	}

	/// <summary>Reads every source and, when the steps to publish changed, replaces what is registered.</summary>
	/// <returns>Whether the worker has to register again.</returns>
	private async Task<bool> RefreshAsync(CancellationToken cancellationToken)
	{
		List<WorkflowStepDescriptor> steps = [.. registration.Steps];

		// A step the worker registers itself wins over a source that lists the same name and version.
		HashSet<(string Name, string Version)> taken = [.. steps.Select(static step => (step.Name, step.Version))];
		foreach (Source source in _sources)
		{
			await ReadAsync(source, cancellationToken).ConfigureAwait(false);
			steps.AddRange(source.Steps.Where(step => taken.Add((step.Name, step.Version))));
		}

		if (steps.SequenceEqual(_listed))
		{
			return false;
		}

		_publication = Fit(registration with { Steps = steps }, logger);
		_listed = steps;
		return true;
	}

	private async Task ReadAsync(Source source, CancellationToken cancellationToken)
	{
		// A source that ignores its token is still busy with the last read, and need not be safe to call twice at once.
		if (source.Pending is { IsCompleted: false })
		{
			return;
		}

		using CancellationTokenSource givenUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		try
		{
			// A source that hangs must not stop the heartbeats, and an interval leaves the worker well clear of being listed as stale.
			source.Pending = source.Read(givenUp.Token);
			IReadOnlyList<WorkflowStepDescriptor> steps = await source.Pending
				.WaitAsync(registration.HeartbeatInterval, timeProvider, cancellationToken)
				.ConfigureAwait(false);

			// Ordered, so that the same steps in another order are no change.
			source.Steps = [.. steps.Where(static step => step is not null)
				.OrderBy(static step => step.Name, StringComparer.Ordinal)
				.ThenBy(static step => step.Version, StringComparer.Ordinal)];
			source.Failing = false;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			await givenUp.CancelAsync().ConfigureAwait(false);
			if (!source.Failing)
			{
				source.Failing = true;
				CatalogLog.StepCatalogSourceFailed(logger, registration.WorkerId, exception);
			}
		}
	}

	/// <summary>One catalogue source and what it last listed.</summary>
	private sealed class Source(Func<CancellationToken, Task<IReadOnlyList<WorkflowStepDescriptor>>> read)
	{
		public Func<CancellationToken, Task<IReadOnlyList<WorkflowStepDescriptor>>> Read => read;

		public IReadOnlyList<WorkflowStepDescriptor> Steps { get; set; } = [];

		public bool Failing { get; set; }

		public Task<IReadOnlyList<WorkflowStepDescriptor>>? Pending { get; set; }
	}
}

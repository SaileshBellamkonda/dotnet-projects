// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Keeps one worker in the worker registry while it runs: registers it, sends a heartbeat every interval, registers it
/// again when the registry no longer knows it, and removes it on the way out.
/// </summary>
/// <remarks>
/// Best-effort throughout: a call that fails is logged and tried again at the next interval, and nothing it does reaches
/// the dispatchers. A failure is logged once, and not again until a call has succeeded.
/// </remarks>
/// <param name="registry">The registry to publish to.</param>
/// <param name="registration">What to publish.</param>
/// <param name="timeProvider">Drives the interval between heartbeats.</param>
/// <param name="logger">Where failures are logged.</param>
internal sealed class WorkerRegistryPublisher(IWorkflowWorkerRegistry registry, WorkflowWorkerRegistration registration, TimeProvider timeProvider, ILogger logger) : IDisposable
{
	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	private readonly CancellationTokenSource _cancellation = new();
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
				if (!registered || !await registry.HeartbeatWorkerAsync(registration.WorkerId, cancellationToken).ConfigureAwait(false))
				{
					await registry.RegisterWorkerAsync(registration, cancellationToken).ConfigureAwait(false);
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
}

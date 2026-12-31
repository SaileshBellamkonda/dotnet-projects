namespace GoldBull.ContainerRuntimes.Selection;

/// <summary>
/// Asks whether a runtime can be used.
/// </summary>
internal static class RuntimeProbe
{
	/// <summary>
	/// Asks whether a runtime can be used.
	/// </summary>
	/// <param name="runtime">The runtime.</param>
	/// <param name="timeout">The longest time the engine may take to answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the failure, or <see langword="null" /> when the engine answered in time.</returns>
	public static async Task<Exception?> ProbeAsync(IContainerRuntime runtime, TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		source.CancelAfter(timeout);

		try
		{
			await runtime.ProbeAsync(source.Token)
				.ConfigureAwait(false);

			return null;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException exception) when (source.IsCancellationRequested)
		{
			return new TimeoutException($"The engine did not answer within {timeout.TotalSeconds:0.###} seconds.", exception);
		}
#pragma warning disable CA1031 // Any failure means that the engine cannot be used; it is reported to the caller.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			return exception;
		}
	}

	/// <summary>
	/// Asks whether a runtime can be used, blocking until it is known.
	/// </summary>
	/// <param name="runtime">The runtime.</param>
	/// <param name="timeout">The longest time the engine may take to answer.</param>
	/// <returns>The failure, or <see langword="null" /> when the engine answered in time.</returns>
	public static Exception? Probe(IContainerRuntime runtime, TimeSpan timeout)
		// Task.Run keeps a caller with a synchronization context from blocking itself.
		=> Task.Run(() => ProbeAsync(runtime, timeout)).GetAwaiter().GetResult();
}

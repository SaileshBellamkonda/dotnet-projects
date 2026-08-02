// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Provides a polling composition helper over <see cref="IContainerLabWaitStrategy"/>.
/// </summary>
/// <remarks>
/// <para>
/// A containerlab node reaching containerlab's own <c>running</c> state is not the same as the node having finished booting, so callers deploy a lab, then poll
/// one of the strategies in this namespace against the published endpoint <c>DeployedContainerLab.GetNodeEndpoint</c> returns (a later piece, not part of this
/// folder) before relying on the node being usable. <see cref="WaitUntilReadyAsync"/> is the composition point: it calls
/// <see cref="IContainerLabWaitStrategy.IsReadyAsync"/> on a fixed interval until it returns <see langword="true"/> or a timeout elapses.
/// </para>
/// </remarks>
/// <seealso cref="IContainerLabWaitStrategy"/>
public static partial class ContainerLabWaitStrategyExtensions
{
	/// <summary>
	/// Polls <paramref name="strategy"/> against <paramref name="endpoint"/> until it reports ready or <paramref name="timeout"/> elapses.
	/// </summary>
	/// <param name="strategy">The readiness check to poll.</param>
	/// <param name="endpoint">The reachable host/port pair to probe.</param>
	/// <param name="timeout">The maximum total time to wait before giving up.</param>
	/// <param name="pollInterval">The delay between one unsuccessful probe and the next.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if <paramref name="strategy"/> reported ready within <paramref name="timeout"/>;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="strategy"/> or <paramref name="endpoint"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeout"/> or <paramref name="pollInterval"/> is negative.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> itself is canceled, as opposed to <paramref name="timeout"/> merely elapsing.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter, independently of <paramref name="timeout"/>:
	/// a canceled <paramref name="cancellationToken"/> propagates as <see cref="OperationCanceledException"/>, while <paramref name="timeout"/> elapsing on its
	/// own returns <see langword="false"/> instead of throwing, so a caller that only cares about the outcome does not need a try/catch.
	/// </para>
	/// <para>
	/// The first probe runs immediately, with no leading delay; <paramref name="pollInterval"/> only separates one unsuccessful probe from the next. Every probe
	/// and every delay observes a single linked token derived from <paramref name="cancellationToken"/> and the internal timeout, so neither can run past
	/// <paramref name="timeout"/>.
	/// </para>
	/// </remarks>
	public static async Task<bool> WaitUntilReadyAsync(
		this IContainerLabWaitStrategy strategy,
		ContainerLabNodeEndpoint endpoint,
		TimeSpan timeout,
		TimeSpan pollInterval,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(strategy);
		ArgumentNullException.ThrowIfNull(endpoint);
		if (timeout < TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The timeout must not be negative.");
		}

		if (pollInterval < TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException(nameof(pollInterval), pollInterval, "The poll interval must not be negative.");
		}

		using CancellationTokenSource timeoutCts = new(timeout);
		using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

		try
		{
			while (true)
			{
				if (await strategy.IsReadyAsync(endpoint, linkedCts.Token).ConfigureAwait(false))
				{
					return true;
				}

				await Task.Delay(pollInterval, linkedCts.Token).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return false;
		}
	}
}

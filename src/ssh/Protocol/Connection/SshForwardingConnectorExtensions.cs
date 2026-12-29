// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// Connects with a forwarding connector within a time.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshForwardingConnectorExtensions
{
	/// <summary>Connects to a target, and gives up when the time runs out.</summary>
	/// <param name="connector">The connector.</param>
	/// <param name="target">The target.</param>
	/// <param name="limit">The time the connect may take; <see cref="Timeout.InfiniteTimeSpan"/> is any.</param>
	/// <param name="timeProvider">What measures <paramref name="limit"/>; <see langword="null"/> is the system clock.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the connection, which the caller owns and disposes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="connector"/> is <see langword="null"/>.</exception>
	/// <exception cref="TimeoutException">Thrown when the time ran out.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The time holds for a connector that does not look at its token too: what it connects after it was given up is
	/// disposed. A failure of the connector is thrown as it is.
	/// </para>
	/// </remarks>
	public static Task<ISshForwardedConnection> ConnectWithinAsync(
		this ISshForwardingConnector connector,
		SshForwardingEndpoint target,
		TimeSpan limit,
		TimeProvider? timeProvider = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connector);

		return RunAsync(connector, target, limit, timeProvider ?? TimeProvider.System, cancellationToken);
	}

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "A connect that was given up holds the cancelled token only, which needs no source.")]
	private static async Task<ISshForwardedConnection> RunAsync(
		ISshForwardingConnector connector,
		SshForwardingEndpoint target,
		TimeSpan limit,
		TimeProvider time,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(limit, time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
		Task<ISshForwardedConnection> connecting = connector.ConnectAsync(target, either.Token).AsTask();

		try
		{
			return await connecting.WaitAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (either.IsCancellationRequested)
		{
			_ = DiscardAsync(connecting);
			cancellationToken.ThrowIfCancellationRequested();

			throw new TimeoutException("The target could not be connected in time.", exception);
		}
	}

	// A connection that is made after it was given up is closed.
	private static async Task DiscardAsync(Task<ISshForwardedConnection> connecting)
	{
		await ((Task)connecting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (connecting.IsCompletedSuccessfully)
		{
			ISshForwardedConnection late = await connecting.ConfigureAwait(false);
			await late.DisposeAsync().ConfigureAwait(false);
		}
	}
}

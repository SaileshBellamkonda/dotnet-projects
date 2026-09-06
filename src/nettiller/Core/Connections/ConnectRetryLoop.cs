// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Runs the connect step of a call, repeating it after a failure that the connect retry policy calls transient.
/// </summary>
/// <remarks>
/// <para>
/// The loop belongs to the client and is the same for every policy: it asks <see cref="IConnectRetryPolicy.IsTransient"/> about the failure of an attempt, waits <see cref="IConnectRetryPolicy.DelayAfter"/> on the clock of
/// the client, and stops at <see cref="IConnectRetryPolicy.MaxAttempts"/> attempts, at a failure that is not transient, or when the caller cancels. A client whose policy allows one attempt does not call this loop.
/// </para>
/// </remarks>
internal static class ConnectRetryLoop
{
	/// <summary>Runs the connect step, repeating it after a transient failure.</summary>
	/// <typeparam name="T">The type of the result of the step.</typeparam>
	/// <param name="policy">Decides which failures are repeated, how often, and how long to wait.</param>
	/// <param name="timeProvider">The clock the waits are measured on.</param>
	/// <param name="connect">One attempt to connect; it must leave nothing open when it fails.</param>
	/// <param name="observer">Told about each repeat before the wait, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token that ends the step, including a wait between two attempts, at once.</param>
	/// <returns>The result of the first attempt that succeeds.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="policy"/>, <paramref name="timeProvider"/> or <paramref name="connect"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The token was cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The failure of the last attempt is thrown as it is. A delay below zero is waited as zero. The observer is a telemetry hook: an exception that it throws is swallowed, so it neither ends the step nor replaces the failure of an
	/// attempt. The one exception is a cancellation thrown while <paramref name="cancellationToken"/> is cancelled: that is the cancellation of the caller, and it ends the step. A cancellation that the observer throws while the token is
	/// not cancelled is a failure of the observer like any other and is swallowed. This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	internal static async Task<T> RunAsync<T>(IConnectRetryPolicy policy, TimeProvider timeProvider, Func<CancellationToken, Task<T>> connect, IConnectRetryObserver? observer, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(policy);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(connect);

		int attempt = 1;
		while (true)
		{
			try
			{
				return await connect(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (attempt < policy.MaxAttempts && !cancellationToken.IsCancellationRequested && policy.IsTransient(ex))
			{
				TimeSpan delay = policy.DelayAfter(attempt, ex);
				if (delay < TimeSpan.Zero)
				{
					delay = TimeSpan.Zero;
				}

				Notify(observer, new ConnectRetry(attempt, policy.MaxAttempts, delay, ex), cancellationToken);
				await Task.Delay(delay, timeProvider, cancellationToken).ConfigureAwait(false);
				attempt++;
			}
		}
	}

	/// <summary>Asks the policy for the observer of one call, without letting the hook fail the call.</summary>
	/// <param name="policy">The connect retry policy of the credential domain.</param>
	/// <param name="telemetry">The telemetry of the client.</param>
	/// <param name="deviceType">The device type of the call.</param>
	/// <param name="span">The connect span of the call, or <see langword="null"/>.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">The token of the call; a cancellation that the hook throws while it is cancelled is the cancellation of the caller and is not swallowed.</param>
	/// <returns>The observer of the policy; <see langword="null"/> when the policy has none, or when its hook threw anything but the cancellation of the caller.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="policy"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The hook threw a cancellation while <paramref name="cancellationToken"/> was cancelled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The hook is a telemetry hook of the policy: a failure of it must not fail the connect or replace its failure.")]
	internal static IConnectRetryObserver? CreateObserver(IConnectRetryPolicy policy, NetTillerTelemetry telemetry, string deviceType, Activity? span, ILogger? logger, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(policy);

		try
		{
			return policy.CreateObserver(telemetry, deviceType, span, logger);
		}
		catch (Exception ex) when (!IsCancellationOfCaller(ex, cancellationToken))
		{
			_ = ex;
			return null;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The observer is a telemetry hook: a failure of it must not end the connect step or replace the failure of an attempt.")]
	private static void Notify(IConnectRetryObserver? observer, ConnectRetry retry, CancellationToken cancellationToken)
	{
		try
		{
			observer?.Retrying(retry);
		}
		catch (Exception ex) when (!IsCancellationOfCaller(ex, cancellationToken))
		{
			_ = ex;
		}
	}

	// Only the cancellation of the caller may leave the guard: a cancellation exception while the token of the call is cancelled. Any other exception of a hook, a cancellation or a timeout of the hook itself included, is its own failure.
	private static bool IsCancellationOfCaller(Exception exception, CancellationToken cancellationToken) =>
		exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
}

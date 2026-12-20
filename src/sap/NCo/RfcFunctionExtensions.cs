// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods for <see cref="IRfcFunction"/> to support resilient RFC function invocation with retry logic.
/// </summary>
/// <remarks>
/// <para>
/// Extension methods in this class enhance RFC function invocation reliability by automatically retrying after a communication or resource failure.
/// </para>
/// </remarks>
public static class RfcFunctionExtensions
{
	/// <summary>
	/// Invokes an RFC function with automatic retry logic on communication and resource failures.
	/// </summary>
	/// <param name="rfcFunction">The RFC function to invoke. Must not be <see langword="null"/>.</param>
	/// <param name="destination">The RFC destination to invoke the function against. Must not be <see langword="null"/>.</param>
	/// <param name="maxRetries">Maximum number of retry attempts on transient failures. Default is 3.</param>
	/// <param name="delayMilliseconds">Milliseconds to wait between retry attempts. Default is 1000 (1 second).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each attempt and while waiting between attempts.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="rfcFunction"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxRetries"/> or <paramref name="delayMilliseconds"/> is negative.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="RfcBaseException">Thrown when the invocation fails with an exception that is not retried, or still fails after the last retry.</exception>
	/// <remarks>
	/// <para>
	/// Only <see cref="RfcCommunicationException"/> and <see cref="RfcResourceException"/>, and their subclasses, are retried, up to <paramref name="maxRetries"/> times, with a wait of
	/// <paramref name="delayMilliseconds"/> milliseconds before each retry. Every other exception propagates at once: a repeated logon failure can lock the SAP account, and an ABAP
	/// exception is the answer of the function module.
	/// </para>
	/// <para>
	/// A communication failure can occur after the function module has run, so retry only a function that is safe to run twice. Cancellation does not interrupt an invocation
	/// that is in progress.
	/// </para>
	/// </remarks>
	public static void InvokeWithRetry(this IRfcFunction rfcFunction,
		RfcDestination destination,
		int maxRetries = 3,
		int delayMilliseconds = 1000,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(rfcFunction);
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentOutOfRangeException.ThrowIfNegative(maxRetries);
		ArgumentOutOfRangeException.ThrowIfNegative(delayMilliseconds);

		int attempt = 0;
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				SapNcoTelemetry.Invoke(rfcFunction, destination);
				return; // Success, exit the method
			}
			catch (RfcBaseException ex) when (attempt < maxRetries && ex is RfcCommunicationException or RfcResourceException)
			{
				attempt++;
				cancellationToken.WaitHandle.WaitOne(delayMilliseconds); // Wait before retrying; a cancellation ends the wait
			}
		}
	}
}

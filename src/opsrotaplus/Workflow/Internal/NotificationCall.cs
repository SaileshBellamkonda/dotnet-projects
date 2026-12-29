// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Calls code that handles an address, so that its failures hold no contact detail.
/// </summary>
internal static class NotificationCall
{
	/// <summary>
	/// Runs a call and replaces its exception, whose text may quote an address.
	/// </summary>
	/// <typeparam name="TResult">The type the call returns.</typeparam>
	/// <param name="callee">What is called, for the failure text, such as "Sms provider" followed by its type name.</param>
	/// <param name="subject">Whom or what the call is for, by identifier.</param>
	/// <param name="call">The call to run.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the call returns.</returns>
	/// <exception cref="NotificationFailedException">Thrown when the call fails.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled and the call ends because of it.</exception>
	public static async Task<TResult> RunAsync<TResult>(
		string callee,
		string subject,
		Func<Task<TResult>> call,
		CancellationToken cancellationToken)
	{
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// A new exception, because the one of the callee may quote the address.
			throw new OperationCanceledException(cancellationToken);
		}
#pragma warning disable CA1031 // Every failure is replaced, whatever its type.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			// A connection failure names its reason, which holds no address.
			string status = exception switch
			{
				HttpRequestException { StatusCode: { } code } => $"status {(int)code}",
				ConnectionException { StatusCode: { } code } refusal => $"{refusal.Reason}, status {code}",
				ConnectionException refusal => refusal.Reason.ToString(),
				_ => exception.GetType().Name,
			};

			throw new NotificationFailedException($"The {callee} failed ({status}) for {subject}.");
		}
	}
}

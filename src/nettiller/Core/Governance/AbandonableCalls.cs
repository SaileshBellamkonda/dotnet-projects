// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Waits for a call into code of the host (a write gate, a connection guard) in a way that the cancellation of the caller always ends, whether or not that code looks at the token it was given.
/// </summary>
/// <remarks>
/// <para>
/// A token is a request, not a guarantee: a gate or a guard that ignores it, or that waits on something that never comes, would hold the caller (and with it the session, the device slot and the lease) for as long as it hangs. The
/// wait ends at the cancellation instead. The call itself cannot be stopped, so it is abandoned: it runs on, its result is dropped, and a failure it ends with later is read, so that it is not left unobserved.
/// </para>
/// <para>
/// Without a bound only the cancellation of the caller ends the wait: a bound is an option that the host has to ask for (<see cref="NetTillerOptions.GovernanceCallTimeout"/>). A call that is already complete when
/// it is handed over costs no task and no registration, and so does a token that can never be canceled, so a gate that answers at once adds nothing to a write.
/// </para>
/// <para>
/// With a bound (<see cref="CallBound"/>) the wait ends at the bound as well, and says so instead of throwing: the call has expired, and the caller turns that into a refusal that fails closed. The timer of the bound is armed immediately before the call
/// is started, and the call is started with a token that is canceled at the bound and when the caller cancels, so a call that looks at its token stops, and a call that does not is abandoned all the same. A call that blocks its calling thread before it
/// returns its task is therefore refused once the bound has passed, provided the task it returns has not ended, but it cannot be abandoned while it blocks: nothing of the caller runs until the call returns, so the caller waits for as long as the call blocks.
/// The cancellation of the caller wins over the bound, and the answer or the failure of an abandoned call that comes later is dropped.
/// </para>
/// </remarks>
internal static partial class AbandonableCalls
{
	/// <summary>The component name of a session write gate, as the log of an expired call names it.</summary>
	internal const string GATE = "gate";

	/// <summary>The component name of a connection guard, as the log of an expired call names it.</summary>
	internal const string GUARD = "guard";

	/// <summary>Waits for a call, and stops waiting when the token is canceled.</summary>
	/// <typeparam name="T">What the call returns.</typeparam>
	/// <param name="call">The call, already started.</param>
	/// <param name="cancellationToken">The token of the caller, which ends the wait.</param>
	/// <returns>A task that returns what the call returned.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled while the call was running, or the call was canceled itself.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. Whatever the call throws is thrown as it is.</para>
	/// </remarks>
	internal static async ValueTask<T> WaitAsync<T>(ValueTask<T> call, CancellationToken cancellationToken)
	{
		if (call.IsCompleted || !cancellationToken.CanBeCanceled)
		{
			return await call.ConfigureAwait(false);
		}

		Task<T> pending = call.AsTask();
		try
		{
			return await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The wait ended at the cancellation, or the call was canceled itself. A call that has not ended is abandoned, and its failure, if it has one, is read whenever it comes.
			ObserveLaterFault(pending);
			throw;
		}
	}

	/// <summary>Starts a call and waits for it, and stops waiting when the caller cancels or when the bound has passed.</summary>
	/// <typeparam name="T">What the call returns.</typeparam>
	/// <typeparam name="TState">What the call needs, passed along so that the delegate that starts it can be static and a call that is made often allocates no closure.</typeparam>
	/// <param name="state">What the call needs.</param>
	/// <param name="start">Starts the call with the token that it is to observe: canceled when the caller cancels and when the bound has passed.</param>
	/// <param name="bound">The time bound.</param>
	/// <param name="component">What is being called, <see cref="GATE"/> or <see cref="GUARD"/>, as the log names it when the call expires.</param>
	/// <param name="cancellationToken">The token of the caller, which ends the wait and always wins over the bound.</param>
	/// <returns>A task that returns the result of the call and <see langword="false"/>, or, when the call had not ended at the bound, <see langword="true"/> and the default of <typeparamref name="T"/>. One warning is logged for a call that expired.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="start"/>, <paramref name="bound"/> or <paramref name="component"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled while the call was running, the call canceled itself while neither the caller nor the bound had, or the call had already ended with a cancellation when it was started.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. Whatever the call throws is thrown as it is, <see cref="TimeoutException"/> included: only the bound makes an expiry. A call that is still
	/// running when it cancels itself because its token was canceled at the bound is an expiry as well. A call that has ended when it is started is returned as it is, whether it ended with an answer or with a failure, and a cancellation that it ended with is a
	/// failure and not an expiry, also when the bound has passed meanwhile (the caller that asked still fails closed, with
	/// the reason code of a failed gate or guard, not the one of the bound). The timer was armed for such a call first, so
	/// that a test and a caller never see a call that is started and not yet bound.
	/// </para>
	/// </remarks>
	internal static async ValueTask<(bool Expired, T? Result)> WaitAsync<T, TState>(TState state, Func<TState, CancellationToken, ValueTask<T>> start, CallBound bound, string component, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(start);
		ArgumentNullException.ThrowIfNull(bound);
		ArgumentNullException.ThrowIfNull(component);

		using CancellationTokenSource expiry = new(bound.Limit, bound.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, expiry.Token);
		ValueTask<T> call = start(state, linked.Token);
		if (call.IsCompleted)
		{
			return (false, await call.ConfigureAwait(false));
		}

		Task<T> pending = call.AsTask();
		try
		{
			return (false, await pending.WaitAsync(linked.Token).ConfigureAwait(false));
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The caller wins, also when the bound has passed too.
			ObserveLaterFault(pending);
			throw;
		}
		catch (OperationCanceledException) when (expiry.IsCancellationRequested)
		{
			ObserveLaterFault(pending);
			CallTimedOut(bound.Logger, component, (long)bound.Limit.TotalMilliseconds);
			return (true, default);
		}
	}

	/// <summary>Logs that a session write gate or a connection guard did not answer within its time bound, and that the call it judged was refused.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="component">What was called: <see cref="GATE"/> or <see cref="GUARD"/>. Nothing of the call is logged: neither the host, nor the device, nor the text of a write.</param>
	/// <param name="timeoutMilliseconds">The bound, in milliseconds.</param>
	[LoggerMessage(NetTillerLogEvents.Governance.CALL_TIMED_OUT, LogLevel.Warning, "A governance call did not answer within its time bound, was abandoned, and the call it judged was refused. Component={Component}, TimeoutMilliseconds={TimeoutMilliseconds}.", EventName = "GovernanceCallTimedOut")]
	internal static partial void CallTimedOut(ILogger logger, string component, long timeoutMilliseconds);

	/// <summary>Reads the failure of a call that nobody waits for any more, so that it is not left unobserved.</summary>
	/// <param name="abandoned">The call.</param>
	internal static void ObserveLaterFault(Task abandoned)
	{
		ArgumentNullException.ThrowIfNull(abandoned);

		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}
}

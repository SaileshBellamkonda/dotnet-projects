// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The filter that asks the approval hooks whether an operation may go on, and refuses it when one of them says no, fails, or does not answer in time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> The client puts it behind its telemetry filter and its audit filter, and in front of the filters that plugins registered, so a denial is an audited operation (<see cref="AuditOutcome.Denied"/>) with a failed span, and a denied operation
/// never reaches a slower filter; see <see cref="GovernanceServices.ComposeFilters"/>. A client builds it only when an approval hook is registered. Being the first of the filters, it also runs before the lease, the
/// connection and the session, so a denial opens and holds nothing.
/// </para>
/// <para>
/// <b>The question of the gate comes first.</b> A call that asks the session write gate for its request as a whole, before it opens anything (the upload of a file), has that question run by this filter before the first hook is asked
/// (<see cref="DeviceOperationContext.AdmitAsync"/>), so an approver is never asked to approve a call that the gate then refuses. A refusal by the gate leaves its reason code on the context and passes through this filter, so the audit filter outside it records
/// the call as denied, and no hook has seen it. A call that has no such question, and a client that has no approval filter, are not changed: the operation asks the question itself, when it starts, and again on a later attempt only after a refusal.
/// </para>
/// <para>
/// <b>Hooks.</b> Every hook is asked in registration order; the first denial wins and stops the chain. A hook gets the whole of <see cref="NetTillerOptions.ApprovalTimeout"/>, measured on the injected
/// <see cref="TimeProvider"/> with a token that is linked to the one of the caller; a hook that answers at once costs no wait. The token the hook receives is canceled at the timeout and when the caller cancels, and a hook
/// that ignores it is given up on all the same once it has returned its task. The timeout starts to bite only then: a hook that blocks the calling thread before it returns the task (a blocking call, sync-over-async) cannot
/// be interrupted, and the caller waits for as long as the hook blocks; the operation is not forwarded meanwhile.
/// </para>
/// <para>
/// <b>The approval that a policy asked for.</b> When command policies asked for the approval of the call (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>), the hooks read the reason codes from the context, and a code is approved only when every hook allowed the call and
/// confirmed the code in its answer (<see cref="ApprovalDecision.Approve"/>). The approved codes are noted on the
/// context, which is what the session write gate sees (<see cref="PolicyContext.ApprovedReasonCodes"/>). A request with
/// a code that no hook confirmed, or that no hook was there to confirm, is refused with
/// the reason code <see cref="UNCONFIRMED_CODE"/> before anything is sent, so a hook that allows everything without
/// naming the code approves nothing. A code that a hook confirms and that no policy asked about is ignored, and a call
/// that no policy asked about is never noted as approved, whatever the hooks answer.
/// </para>
/// <para>
/// <b>Fail closed.</b> A hook that throws (at once or in its task), answers <see langword="null"/>, cancels itself, or has not answered when the time has passed denies, with the reason code <see cref="FAILED_CODE"/> or
/// <see cref="TIMED_OUT_CODE"/>. What the hook threw is never in the message and never chained, and the late failure of a hook that was given up on is read and dropped. The cancellation of the <b>caller</b> is never a denial: it
/// passes through as the <see cref="OperationCanceledException"/> it is. A fatal <see cref="OutOfMemoryException"/> is not caught.
/// </para>
/// <para>
/// <b>The refusal</b> is a <see cref="DeviceUnsupportedException"/> (failure kind <see cref="NetTillerFailureKind.Unsupported"/>, so no new failure kind) with a fixed message that holds the reason code and nothing else: not the host,
/// not the device, not a value of the call. Before it throws, the filter notes the reason code on the context of the call (<see cref="DeviceOperationContext.DenialReasonCode"/>), which is how the audit filter outside it records the
/// call as <see cref="AuditOutcome.Denied"/> with that code.
/// </para>
/// </remarks>
internal sealed class ApprovalOperationFilter : INetTillerOperationFilter
{
	/// <summary>The reason code of a hook that did not answer within the timeout.</summary>
	internal const string TIMED_OUT_CODE = "approval.timeout";

	/// <summary>The reason code of a hook that threw, answered nothing, or cancelled itself.</summary>
	internal const string FAILED_CODE = "approval.failed";

	/// <summary>The reason code of a request that a policy asked to have approved when no hook confirmed the code it was asked under.</summary>
	internal const string UNCONFIRMED_CODE = "policy.approval-unconfirmed";

	private static readonly ApprovalDecision _timedOut = ApprovalDecision.Deny(TIMED_OUT_CODE);

	private static readonly ApprovalDecision _failed = ApprovalDecision.Deny(FAILED_CODE);

	private readonly IApprovalHook[] _hooks;

	private readonly TimeProvider _timeProvider;

	private readonly TimeSpan _timeout;

	/// <summary>Initializes a new instance of the <see cref="ApprovalOperationFilter"/> class.</summary>
	/// <param name="hooks">The hooks, in registration order.</param>
	/// <param name="timeProvider">The clock of the timeout.</param>
	/// <param name="timeout">The time each hook has to answer: <see cref="NetTillerOptions.ApprovalTimeout"/> of the domain.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hooks"/> or <paramref name="timeProvider"/> is <see langword="null"/>, or <paramref name="hooks"/> holds a <see langword="null"/> hook.</exception>
	internal ApprovalOperationFilter(IReadOnlyList<IApprovalHook> hooks, TimeProvider timeProvider, TimeSpan timeout)
	{
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(timeProvider);

		_hooks = [.. hooks];
		foreach (IApprovalHook hook in _hooks)
		{
			ArgumentNullException.ThrowIfNull(hook);
		}

		_timeProvider = timeProvider;
		_timeout = timeout;
	}

	/// <inheritdoc/>
	public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		await context.AdmitAsync(cancellationToken).ConfigureAwait(false);

		// The codes under which policies asked for approval are taken before the first hook is asked, and each hook must confirm every one of them: a code that one hook did not confirm is not approved.
		IReadOnlyList<string> asked = context.ApprovalReasonCodes;
		HashSet<string>? confirmed = asked.Count == 0 ? null : new HashSet<string>(asked, StringComparer.Ordinal);
		foreach (IApprovalHook hook in _hooks)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ApprovalDecision decision = await AskAsync(hook, context, cancellationToken).ConfigureAwait(false);
			if (!decision.Allowed)
			{
				context.NoteDenial(decision.ReasonCode);
				throw new DeviceUnsupportedException($"The operation was refused by the approval hook (reason code: {decision.ReasonCode}). Nothing was sent to the device.");
			}

			confirmed?.IntersectWith(decision.ApprovedReasonCodes);
		}

		if (confirmed is not null)
		{
			ApproveOrRefuse(context, asked, confirmed);
		}

		return await continuation(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gives the approval that policies asked for when every hook confirmed every code, and refuses the request when one did not.</summary>
	/// <param name="context">The context of the call, on which the approval is noted or the refusal recorded.</param>
	/// <param name="asked">The codes under which policies asked for approval; at least one.</param>
	/// <param name="confirmed">The codes of <paramref name="asked"/> that every hook that was asked allowed and confirmed.</param>
	/// <exception cref="DeviceUnsupportedException">A code was not confirmed by every hook, or there was no hook to confirm it; nothing was sent to the device.</exception>
	private void ApproveOrRefuse(DeviceOperationContext context, IReadOnlyList<string> asked, HashSet<string> confirmed)
	{
		// "Every hook confirmed it" is true of no hook at all, so without a hook nothing is approved.
		if (_hooks.Length == 0 || confirmed.Count < asked.Count)
		{
			context.NoteDenial(UNCONFIRMED_CODE);
			throw new DeviceUnsupportedException($"The request needs an approval that no approval hook confirmed (reason code: {UNCONFIRMED_CODE}). Nothing was sent to the device.");
		}

		context.NoteApproved(asked);
	}

	/// <summary>Reads the failure of a hook that nobody waits for any more, so that it is not left unobserved.</summary>
	/// <param name="abandoned">The task of the hook.</param>
	private static void ObserveLaterFault(Task abandoned) =>
		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a hook throws is a failure of the hook, which denies the operation; its text is never passed on.")]
	private static Task<ApprovalDecision> Start(IApprovalHook hook, DeviceOperationContext context, CancellationToken cancellationToken)
	{
		try
		{
			// A hook that has completed successfully gives the cached completed task, so a hook that answers at once costs no allocation.
			return hook.RequestAsync(context, cancellationToken).AsTask();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Task.FromException<ApprovalDecision>(ex);
		}
	}

	/// <summary>Asks one hook, and answers a denial for a hook that throws, answers nothing, or does not answer in time.</summary>
	/// <param name="hook">The hook.</param>
	/// <param name="context">The context of the operation.</param>
	/// <param name="cancellationToken">The token of the caller.</param>
	/// <returns>The decision of the hook, or the denial that stands for its failure.</returns>
	/// <exception cref="OperationCanceledException">The caller canceled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a hook throws is a failure of the hook, which denies the operation; its text is never passed on.")]
	private async ValueTask<ApprovalDecision> AskAsync(IApprovalHook hook, DeviceOperationContext context, CancellationToken cancellationToken)
	{
		using CancellationTokenSource expiry = new(_timeout, _timeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, expiry.Token);
		Task<ApprovalDecision> pending = Start(hook, context, linked.Token);
		try
		{
			// WaitAsync ends the wait when the token is canceled even if the hook ignores it.
			return await pending.WaitAsync(linked.Token).ConfigureAwait(false) ?? _failed;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			ObserveLaterFault(pending);
			throw;
		}
		catch (OperationCanceledException) when (expiry.IsCancellationRequested)
		{
			ObserveLaterFault(pending);
			return _timedOut;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return _failed;
		}
	}
}

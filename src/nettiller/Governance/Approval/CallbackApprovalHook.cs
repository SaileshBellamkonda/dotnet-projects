// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// The approval hook that asks the callback of the host and reports only the reason codes that were asked and that the callback listed.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the hook approves.</b> The hook answers with the codes of <see cref="DeviceOperationContext.ApprovalReasonCodes"/>, in the order in which they were asked, that the answer of the callback lists in <see cref="ApprovalDecision.ApprovedReasonCodes"/>: a code that the callback lists
/// and that nobody asked about is not reported, and a callback that lists no asked code approves nothing, which the client reads as a request that no hook confirmed. A call that no policy asked about has no code, so nothing is reported for it. A denial of the callback is passed on with
/// its reason code and without the codes it lists, which mean something on an allowance only.
/// </para>
/// <para>
/// <b>Failure.</b> The hook catches nothing. A callback that throws, in the call or in its task, and a callback that answers <see langword="null"/> (which the hook turns into an exception with a fixed message) fail the hook, and the client refuses the operation with the reason code
/// <c>approval.failed</c> and never uses what the callback threw; the cancellation of the token, by the caller or by the timeout of the client, is read by the client in the same place and is a cancellation or the reason code <c>approval.timeout</c>. A handler that caught here could only
/// weaken that mapping, or carry the text of a failure into a message.
/// </para>
/// <para>
/// The instance is a singleton, shared by every credential domain and by all callers, and the callback is called concurrently.
/// </para>
/// </remarks>
internal sealed class CallbackApprovalHook : IApprovalHook
{
	private readonly ApprovalCallback _callback;

	/// <summary>Initializes a new instance of the <see cref="CallbackApprovalHook"/> class.</summary>
	/// <param name="callback">The callback of the host that decides.</param>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	internal CallbackApprovalHook(ApprovalCallback callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		_callback = callback;
	}

	/// <summary>Determines whether the hook asks a callback.</summary>
	/// <param name="callback">The callback to compare with.</param>
	/// <returns><see langword="true"/> when <paramref name="callback"/> equals the callback of the hook as a delegate (the same method on the same target), which reads neither of them; two delegates that were made from the same method group are equal.</returns>
	internal bool Uses(ApprovalCallback callback) => _callback.Equals(callback);

	/// <summary>Asks the callback and reports the answer with the codes that were asked and listed.</summary>
	/// <param name="context">What the hook may know about the operation, given to the callback as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the callback, given to the callback as it is.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision: a denial with the reason code of the callback, or an allowance that approves the codes that were asked and that the callback listed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The callback answered <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public async ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		ApprovalDecision answer = await _callback(context, cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The approval callback answered nothing.");
		if (!answer.Allowed)
		{
			return ApprovalDecision.Deny(answer.ReasonCode);
		}

		// The codes that were asked, in that order, that the callback listed: a listed code that nobody asked about is dropped here, and a callback that lists none approves nothing.
		HashSet<string> listed = new(answer.ApprovedReasonCodes, StringComparer.Ordinal);
		return ApprovalDecision.Approve(context.ApprovalReasonCodes.Where(listed.Contains), answer.ReasonCode);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// The function of a host that decides whether an operation of the client may go on: the callback that <see cref="ApprovalBuilderExtensions.AddCallbackApproval"/> turns into an approval hook.
/// </summary>
/// <param name="context">What the callback may know about the operation: the same object that every approval hook of the call is given. It holds who is calling (<see cref="DeviceOperationContext.Actor"/>), the device, the operation (<see cref="DeviceOperationContext.Kind"/>), how many commands the call
/// carries (<see cref="DeviceOperationContext.CommandCount"/>) and the reason codes under which policies asked for approval (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>). It holds no command text, no output and no secret, and the callback must treat it as read-only: <see cref="DeviceOperationContext.Items"/> is a free-form dictionary that NetTiller.Core never reads, so a write to it changes neither the approval nor the decision of the session write gate nor the audit record.</param>
/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while deciding; it is canceled when the caller cancels and when <see cref="NetTillerOptions.ApprovalTimeout"/> has passed.</param>
/// <returns>
/// A <see cref="ValueTask{TResult}"/> that returns the decision: <see cref="ApprovalDecision.Deny"/> to refuse the operation, <see cref="ApprovalDecision.Approve"/> to allow it and name the reason codes that were approved, or <see cref="ApprovalDecision.Allow"/> to allow it without approving any code. A
/// <see langword="null"/> decision is a refusal.
/// </returns>
/// <remarks>
/// <para>
/// <b>The callback names the codes it approves.</b> When a policy asked for approval, the codes are in <see cref="DeviceOperationContext.ApprovalReasonCodes"/>, and the callback approves a code by listing it in the decision (<see cref="ApprovalDecision.Approve"/>). A decision that only allows, as
/// <see cref="ApprovalDecision.Allow"/> does, approves no code, so a request that a policy wants approved is then refused with the reason code <c>policy.approval-unconfirmed</c>. The approval hook that wraps the callback passes on only the codes that were asked and that the decision lists, so a code that
/// the callback lists and that nobody asked about approves nothing. A callback that lists every code it is shown without reviewing it approves what it did not review.
/// </para>
/// <para>
/// <b>Every operation.</b> The callback is asked for every kind of operation, reads included, not only for those that a policy sent for approval: for those, <see cref="DeviceOperationContext.ApprovalReasonCodes"/> is empty, and an allowance is all that the callback owes. A callback that only wants to
/// approve requests that a policy asked about allows the others without codes. NetTiller.Core asks a hook once for a caller-defined operation (<see cref="INetTillerClient.ExecuteAsync{T}"/>), as the kind <see cref="DeviceOperationKind.Execute"/> with no command counted, and does not ask at all for what a
/// caller does on a session that was opened by hand (<see cref="INetTillerDeviceClient.OpenAsync"/>); the batch and configuration steps of the product run inside such an operation. A write that a policy sends for approval on the Execute, open-session, step and upload paths is therefore refused by the session
/// write gate before any hook has confirmed a code, and no callback can approve it.
/// </para>
/// <para>
/// <b>The text of a command is not shown.</b> The approval hooks of the client see only the number of commands of a call, so the approval binds the reason code and not the commands that were sent.
/// </para>
/// <para>
/// <b>Fail closed.</b> A callback that throws, that returns a <see langword="null"/> decision, that cancels itself or that has not returned within <see cref="NetTillerOptions.ApprovalTimeout"/> (a per-domain option of NetTiller.Core, 30 seconds by default) refuses the operation with the reason code
/// <c>approval.failed</c> or <c>approval.timeout</c> and a fixed message; what the callback threw is neither logged nor chained. The reason code of a denial that the callback returns itself (<see cref="ApprovalDecision.Deny"/>) is different: it reaches the caller in the message of the exception and the audit record of the
/// denial. The grammar of a reason code bounds it to at most 64 lowercase letters and digits with single separators, no white space, so it cannot carry free text or a secret, but the author of a callback must know that the code is shown. The callback must be safe for concurrent calls, must not block before it returns its task, and should observe <paramref name="cancellationToken"/>: a callback that blocks its calling
/// thread cannot be interrupted by the timeout.
/// </para>
/// </remarks>
public delegate ValueTask<ApprovalDecision?> ApprovalCallback(DeviceOperationContext context, CancellationToken cancellationToken);

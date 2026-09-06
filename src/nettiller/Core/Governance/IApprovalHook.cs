// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Decides whether an operation of the client may go on: the plug-in point for a change window, a ticket check, a four-eyes approval or a kill switch.
/// </summary>
/// <remarks>
/// <para>
/// Register a hook with <c>AddApprovalHook</c> on the builder (<see cref="GovernanceBuilderExtensions"/>). A hook is a singleton shared by every credential domain and by all callers, so it must be safe for concurrent
/// calls; <see cref="DeviceOperationContext.CredentialDomain"/> tells it which domain a call belongs to, and <see cref="DeviceOperationContext.Kind"/> which operation is asked for. A hook sees <b>every</b> kind of operation,
/// reads included; it decides on what the context holds (it holds no command, no output and no secret), and a hook that must tell kinds apart does so by <see cref="DeviceOperationContext.Kind"/>.
/// </para>
/// <para>
/// <b>Position.</b> The client asks the hooks in a filter that runs first among the filters of plugins, so a denied operation never reaches another filter, and inside the audit and the telemetry filter, so a denial is an audited,
/// failed operation with a span. The hooks run before the client takes a lease on the device and before it opens a connection: a denial opens nothing and holds nothing.
/// </para>
/// <para>
/// <b>Several hooks.</b> Every hook is asked, one after the other in registration order; the first denial wins and stops the chain, and the operation runs only when all of them allow it.
/// </para>
/// <para>
/// <b>A request that a policy wants approved.</b> A command policy can ask for approval instead of refusing (<see cref="CommandPolicyDecision.RequireApproval"/>). The reason codes under which policies asked are on the context when the hooks are asked
/// (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>), the first of them at <c>ApprovalReasonCodes[0]</c>, and the list is empty for every call that no policy asked about. A hook that approves such a request must confirm the codes it approved, and only codes it knows, by answering
/// <see cref="ApprovalDecision.Approve"/>: the call goes on only when every hook allows it and every hook confirms every code. A hook that allows without confirming a code approves nothing for it, so a hook that allows everything, and a hook written before policies could ask for approval,
/// cannot approve such a request: it is refused with the reason code <c>policy.approval-unconfirmed</c> before anything
/// is sent, and a container with no hook refuses it with the reason code <c>policy.approval-unavailable</c>. A hook
/// that confirms every code it is shown without reviewing it approves what it did not review.
/// </para>
/// <para>
/// <b>Fail closed.</b> A hook that throws, that answers <see langword="null"/>, that cancels itself, or that has not answered within <see cref="NetTillerOptions.ApprovalTimeout"/> (measured on the <see cref="TimeProvider"/>
/// of the client; each hook has the whole time) denies the operation, with the reason code <c>approval.failed</c> or <c>approval.timeout</c> and a fixed message; what the hook threw is neither logged nor chained. The
/// token a hook receives is canceled at the timeout and when the caller cancels, but a hook that ignores it is given up on all the same once it has returned its task, and its late result is dropped. The timeout cannot
/// interrupt a hook that blocks its calling thread before it returns the task (a blocking call, sync-over-async): the operation is not forwarded meanwhile, but the caller waits for as long as the hook blocks. So a hook must
/// return at once and do its I/O asynchronously. The cancellation of the <b>caller</b> is never a denial: it reaches the caller as the <see cref="OperationCanceledException"/> it is.
/// </para>
/// <para>
/// <b>A denial</b> reaches the caller as a <see cref="DeviceUnsupportedException"/> (failure kind <see cref="NetTillerFailureKind.Unsupported"/>) whose message is fixed text with the reason code and nothing else: neither the
/// host nor any other value of the call. The limits of the filters apply: a caller-defined operation (<see cref="INetTillerClient.ExecuteAsync{T}"/>) is asked about once, as a whole, as the kind <see cref="DeviceOperationKind.Execute"/> with no command counted, and what a
/// caller does on an open session (<see cref="INetTillerDeviceClient.OpenAsync"/>) is not asked about at all. The batch and configuration steps and activities of the product run inside such a caller-defined operation, so a hook
/// that gates only the writes must gate <see cref="DeviceOperationKind.Execute"/> as well.
/// </para>
/// </remarks>
public interface IApprovalHook
{
	/// <summary>Decides whether an operation may go on.</summary>
	/// <param name="context">What the hook may know about the operation; the same instance goes to every hook and filter of the call.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the answer; it is canceled when the caller cancels and when <see cref="NetTillerOptions.ApprovalTimeout"/> has passed.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision. A <see langword="null"/> decision is a denial.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken);
}

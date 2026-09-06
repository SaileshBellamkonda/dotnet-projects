// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The check that the client makes next to its preflight: it asks the command policies about the commands of a request and refuses the request when one of them denies it.
/// </summary>
/// <remarks>
/// <para>
/// The policies are asked in registration order, all must allow, and the first denial wins and stops the chain. A denial is a <see cref="DeviceUnsupportedException"/> (failure kind
/// <see cref="NetTillerFailureKind.Unsupported"/>) with a fixed message that holds the reason code and nothing else: never a command, a line or a pattern. A policy that throws, or answers <see langword="null"/>, denies with the
/// reason code <see cref="FAILED_CODE"/>, and what it threw is neither in the message nor chained, because it may quote the command. A fatal <see cref="OutOfMemoryException"/> is not caught.
/// </para>
/// <para>
/// <b>A request that asks for approval.</b> A policy that answers <see cref="CommandPolicyDecision.RequireApproval"/> does not refuse the request: the enforcer asks the policies after it all the same (a denial still wins and stops the chain), and when none
/// refuses it notes the distinct reason codes of the requests, in the order the policies asked, on the operation
/// context (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>), which the approval hooks read and must confirm.
/// <see cref="CheckApprovalPath"/> then makes sure that someone can answer: a request
/// that asks for approval in a container with no approval hook is refused with the reason code <see cref="APPROVAL_UNAVAILABLE_CODE"/>, because nothing would ever ask for the approval and the request would go on as if it had been given.
/// </para>
/// <para>
/// The check is synchronous and makes no connection, takes no lease and logs nothing; the client calls it before the credentials are looked up and before the pipeline, so a denied request reaches no filter, no hook and no
/// session. A denial leaves the reason code on the operation context (<see cref="DeviceOperationContext.DenialReasonCode"/>), and the client writes the <see cref="AuditOutcome.Denied"/> event of the request itself, since the audit
/// filter of the pipeline never sees it.
/// </para>
/// <para>
/// The policies are given a <see cref="PolicyContext"/>, which the enforcer makes from the operation context of the call once, after it has found that a policy is registered, and hands to every policy of the chain. A client with
/// no policy makes no context for the check.
/// </para>
/// </remarks>
internal static class CommandPolicyEnforcer
{
	/// <summary>The reason code of a policy that threw or answered nothing.</summary>
	internal const string FAILED_CODE = "policy.failed";

	/// <summary>The reason code of a request that asks for approval when the container has no approval hook.</summary>
	internal const string APPROVAL_UNAVAILABLE_CODE = "policy.approval-unavailable";

	private static readonly CommandPolicyDecision _failed = CommandPolicyDecision.Deny(FAILED_CODE);

	/// <summary>Asks the policies about a request of one command, and makes the exception of a denial.</summary>
	/// <param name="policies">The policies, in registration order; an empty list is no check.</param>
	/// <param name="operation">The operation context of the call, from which the policies' <see cref="PolicyContext"/> is made.</param>
	/// <param name="command">The command; it is shown to the policies as a list of one.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when every policy allowed it. The reason code of the denial is noted on <paramref name="operation"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="policies"/>, <paramref name="operation"/> or <paramref name="command"/> is <see langword="null"/>.</exception>
	internal static DeviceUnsupportedException? Check(IReadOnlyList<ICommandPolicy> policies, DeviceOperationContext operation, string command)
	{
		ArgumentNullException.ThrowIfNull(policies);
		ArgumentNullException.ThrowIfNull(operation);
		ArgumentNullException.ThrowIfNull(command);

		return policies.Count == 0 ? null : Check(policies, operation, [command]);
	}

	/// <summary>Asks the policies about a request, and makes the exception of a denial.</summary>
	/// <param name="policies">The policies, in registration order; an empty list is no check.</param>
	/// <param name="operation">The operation context of the call, from which the policies' <see cref="PolicyContext"/> is made.</param>
	/// <param name="commands">The commands or configuration lines of the call, which the preflight has found to be single lines.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when every policy allowed it. The reason code of the denial is noted on <paramref name="operation"/>, where the audit reads it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="policies"/>, <paramref name="operation"/> or <paramref name="commands"/> is <see langword="null"/>.</exception>
	internal static DeviceUnsupportedException? Check(IReadOnlyList<ICommandPolicy> policies, DeviceOperationContext operation, IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(policies);
		ArgumentNullException.ThrowIfNull(operation);
		ArgumentNullException.ThrowIfNull(commands);

		if (policies.Count == 0)
		{
			return null;
		}

		PolicyContext context = PolicyContext.From(operation);
		List<string>? approvalCodes = null;
		for (int index = 0; index < policies.Count; index++)
		{
			CommandPolicyDecision decision = Ask(policies[index], context, commands);
			if (decision.Allowed)
			{
				continue;
			}

			if (decision.RequiresApproval)
			{
				// Not a refusal: the hooks decide. A later policy can still refuse, and then nothing is noted.
				(approvalCodes ??= []).Add(decision.ReasonCode);
				continue;
			}

			operation.NoteDenial(decision.ReasonCode);
			return new DeviceUnsupportedException($"The request was refused by the command policy (reason code: {decision.ReasonCode}). Nothing was sent to the device.");
		}

		if (approvalCodes is not null)
		{
			operation.NoteApprovalRequired(approvalCodes);
		}

		return null;
	}

	/// <summary>Makes the exception that refuses a request that a policy asked to have approved when the container has no approval hook to ask.</summary>
	/// <param name="operation">The operation context of the call, on which the policies noted the approval they asked for.</param>
	/// <param name="approvalAvailable"><see langword="true"/> when the client has the filter that asks the approval hooks, which it has when a hook is registered.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when the request asks for no approval or a hook can answer. The reason code <see cref="APPROVAL_UNAVAILABLE_CODE"/> is noted on <paramref name="operation"/>, where the audit reads it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	internal static DeviceUnsupportedException? CheckApprovalPath(DeviceOperationContext operation, bool approvalAvailable)
	{
		ArgumentNullException.ThrowIfNull(operation);

		if (approvalAvailable || operation.ApprovalReasonCodes.Count == 0)
		{
			return null;
		}

		operation.NoteDenial(APPROVAL_UNAVAILABLE_CODE);
		return new DeviceUnsupportedException($"The request needs an approval and no approval hook is registered (reason code: {APPROVAL_UNAVAILABLE_CODE}). Nothing was sent to the device.");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a policy throws is a failure of the policy, which denies the request; its text may quote a command and is never passed on.")]
	private static CommandPolicyDecision Ask(ICommandPolicy policy, PolicyContext context, IReadOnlyList<string> commands)
	{
		try
		{
			return policy.Evaluate(context, commands) ?? _failed;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return _failed;
		}
	}
}

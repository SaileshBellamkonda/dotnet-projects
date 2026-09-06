// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The answer of an <see cref="ICommandPolicy"/> to the commands of a request: allowed, denied or allowed only after approval, with a short reason code.
/// </summary>
/// <remarks>
/// <para>
/// <b>The reason code is not free text.</b> It has the grammar of the code of an <see cref="ApprovalDecision"/>: one to 64 characters of lowercase ASCII letters and digits, starting with a letter, with a single <c>.</c>,
/// <c>-</c> or <c>_</c> between two runs of them, and a code outside that grammar is refused with an <see cref="ArgumentException"/> when the decision is created. The code of a denial is the only thing the refusal tells the caller
/// (it is in the fixed message of the <see cref="DeviceUnsupportedException"/> the client throws), so a policy cannot put a command or a pattern into an exception or a log by accident.
/// </para>
/// <para>
/// The client itself denies with the code <c>policy.failed</c> when a policy throws or answers <see langword="null"/>. The reference policy (<see cref="CommandPolicyOptions"/>) denies with <c>policy.denied</c> for a command that
/// matches a deny pattern and <c>policy.not-allowed</c> for a command that matches no allow pattern. <see cref="ALLOWED_CODE"/> and <see cref="DENIED_CODE"/> are the defaults of <see cref="Allow"/> and <see cref="Deny"/>.
/// </para>
/// <para>
/// <b>Allowed only after approval.</b> A policy that wants a person or a system to approve a request, and not to refuse it, answers <see cref="RequireApproval"/>: a decision that is not allowed and has <see cref="RequiresApproval"/> set. The
/// client does not refuse such a request when no other policy refuses it. It notes the reason code on the operation (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>), and the approval hooks (<see cref="IApprovalHook"/>), which are asked next, read it
/// there: the request goes on only when every hook allows it and confirms the code (<see cref="ApprovalDecision.Approve"/>), a hook that allows without confirming it approves nothing and the request is refused with the reason code <c>policy.approval-unconfirmed</c>, and a container
/// with no approval hook refuses it with the reason code <c>policy.approval-unavailable</c>. A reader that does not
/// know the flag sees an ordinary denial, so a request that asks for approval is never allowed by a reader that cannot
/// ask for it. The flag dominates: a decision that has it set is never allowed, whatever <see cref="Allowed"/> was set
/// to and in whichever order the two were set, so a decision that says both is a request for approval and not an
/// allowance.
/// </para>
/// <para>
/// The members are init-only and the type is not positional, so a member can be added in a later release without breaking a caller that creates or copies decisions.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record CommandPolicyDecision
{
	private readonly bool _allowed;

	private readonly bool _requiresApproval;

	/// <summary>The reason code that <see cref="Allow"/> uses when it is given none: <c>policy.allowed</c>.</summary>
	public const string ALLOWED_CODE = "policy.allowed";

	/// <summary>The reason code that <see cref="Deny"/> uses when it is given none: <c>policy.denied</c>.</summary>
	public const string DENIED_CODE = "policy.denied";

	/// <summary>The reason code that <see cref="RequireApproval"/> uses when it is given none: <c>policy.approval-required</c>.</summary>
	public const string APPROVAL_REQUIRED_CODE = "policy.approval-required";

	/// <summary>Gets whether the request may go on.</summary>
	/// <value><see langword="true"/> to let the request run; <see langword="false"/> to refuse it, and always <see langword="false"/> when <see cref="RequiresApproval"/> is set, whatever the value that was set.</value>
	public required bool Allowed
	{
		get => _allowed;
		init => _allowed = value && !_requiresApproval;
	}

	/// <summary>Gets the reason code of the decision.</summary>
	/// <value>A code inside the grammar described on <see cref="CommandPolicyDecision"/>.</value>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value being set is outside the grammar; the message does not repeat it.</exception>
	public required string ReasonCode
	{
		get;
		init => field = ReasonCodes.Check(value);
	}

	/// <summary>Gets whether the request may go on only when the approval hooks allow it.</summary>
	/// <value><see langword="true"/> on a decision that is not allowed and asks for approval (see <see cref="RequireApproval"/>); <see langword="false"/> by default. Setting it makes the decision not allowed, whatever <see cref="Allowed"/> says.</value>
	public bool RequiresApproval
	{
		get => _requiresApproval;
		init
		{
			_requiresApproval = value;
			if (value)
			{
				_allowed = false;
			}
		}
	}

	/// <summary>Creates a decision that lets the request run.</summary>
	/// <param name="reasonCode">The reason code; <see cref="ALLOWED_CODE"/> when omitted.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar.</exception>
	public static CommandPolicyDecision Allow(string reasonCode = ALLOWED_CODE) => new() { Allowed = true, ReasonCode = reasonCode };

	/// <summary>Creates a decision that refuses the request.</summary>
	/// <param name="reasonCode">The reason code; <see cref="DENIED_CODE"/> when omitted.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar.</exception>
	public static CommandPolicyDecision Deny(string reasonCode = DENIED_CODE) => new() { Allowed = false, ReasonCode = reasonCode };

	/// <summary>Creates a decision that lets the request run only when the approval hooks allow it.</summary>
	/// <param name="reasonCode">The reason code the hooks read (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>); <see cref="APPROVAL_REQUIRED_CODE"/> when omitted.</param>
	/// <returns>The decision: not allowed, with <see cref="RequiresApproval"/> set.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar.</exception>
	public static CommandPolicyDecision RequireApproval(string reasonCode = APPROVAL_REQUIRED_CODE) => new() { Allowed = false, RequiresApproval = true, ReasonCode = reasonCode };
}

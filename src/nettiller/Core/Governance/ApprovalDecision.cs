// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The answer of an <see cref="IApprovalHook"/> to a request: allowed or denied, with a short reason code.
/// </summary>
/// <remarks>
/// <para>
/// <b>The reason code is not free text.</b> It is one to 64 characters of lowercase ASCII letters and digits, starting with a letter, with a single <c>.</c>, <c>-</c> or <c>_</c> between two runs of them
/// (<c>change-window.closed</c>, <c>ticket_missing</c>), and a code outside that grammar is refused with an <see cref="ArgumentException"/> when the decision is created. The code of a denial is the only thing the refusal
/// tells the caller (it is in the fixed message of the <see cref="DeviceUnsupportedException"/> the client throws), so a hook cannot put a host name, a ticket text or a command into an exception or a log by accident.
/// </para>
/// <para>
/// The client itself denies with two codes of its own when a hook fails closed: <c>approval.timeout</c> when the hook did not answer within <see cref="NetTillerOptions.ApprovalTimeout"/>, and
/// <c>approval.failed</c> when the hook threw, answered <see langword="null"/>, or cancelled itself. <see cref="ALLOWED_CODE"/> and <see cref="DENIED_CODE"/> are the defaults of <see cref="Allow"/> and <see cref="Deny"/>.
/// </para>
/// <para>
/// <b>Confirming the approval that a policy asked for.</b> A command policy can ask for approval instead of refusing (<see cref="CommandPolicyDecision.RequireApproval"/>), and the reason codes under which policies asked are on the context
/// (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>). A hook that approves such a request says which codes it approved by answering <see cref="Approve"/> (or by setting <see cref="ApprovedReasonCodes"/>), and an allowance that confirms nothing,
/// which is what <see cref="Allow"/> is and what every hook that was written before policies could ask for approval answers, approves nothing: the request is refused with the reason code <c>policy.approval-unconfirmed</c> and nothing is sent. A code
/// that a hook confirms and that no policy asked about is ignored. The codes only mean something on an allowance, and a request goes on only when every hook allowed it and every hook confirmed every code.
/// </para>
/// <para>
/// The members are init-only and the type is not positional, so a member can be added in a later release without breaking a caller that creates or copies decisions. The decisions are compared as values, the confirmed codes included.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record ApprovalDecision
{
	private readonly ReasonCodeList _approved;

	/// <summary>The reason code that <see cref="Allow"/> uses when it is given none: <c>approval.allowed</c>.</summary>
	public const string ALLOWED_CODE = "approval.allowed";

	/// <summary>The reason code that <see cref="Deny"/> uses when it is given none: <c>approval.denied</c>.</summary>
	public const string DENIED_CODE = "approval.denied";

	/// <summary>Gets whether the operation may go on.</summary>
	/// <value><see langword="true"/> to let the operation run; <see langword="false"/> to refuse it.</value>
	public required bool Allowed { get; init; }

	/// <summary>Gets the reason code of the decision.</summary>
	/// <value>A code inside the grammar described on <see cref="ApprovalDecision"/>.</value>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value being set is outside the grammar; the message does not repeat it.</exception>
	public required string ReasonCode
	{
		get;
		init => field = ReasonCodes.Check(value);
	}

	/// <summary>Gets the reason codes under which a policy asked for approval that the hook approved.</summary>
	/// <value>A read-only copy of the codes, without a repeated code and in order; empty by default, which confirms nothing. Each code is inside the grammar described on <see cref="ApprovalDecision"/>.</value>
	/// <exception cref="ArgumentNullException">The value being set, or one of its codes, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A code being set is outside the grammar; the message does not repeat it.</exception>
	/// <remarks>The codes are meaningful on an allowance only. A hook confirms the codes it was shown in <see cref="DeviceOperationContext.ApprovalReasonCodes"/> and only those it knows: a hook that echoes every code blindly approves what it did not review.</remarks>
	public IReadOnlyCollection<string> ApprovedReasonCodes
	{
		get => _approved.Items;
		init => _approved = ReasonCodeList.Of(value);
	}

	/// <summary>Creates a decision that lets the operation run.</summary>
	/// <param name="reasonCode">The reason code; <see cref="ALLOWED_CODE"/> when omitted.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar.</exception>
	public static ApprovalDecision Allow(string reasonCode = ALLOWED_CODE) => new() { Allowed = true, ReasonCode = reasonCode };

	/// <summary>Creates a decision that refuses the operation.</summary>
	/// <param name="reasonCode">The reason code; <see cref="DENIED_CODE"/> when omitted.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar.</exception>
	public static ApprovalDecision Deny(string reasonCode = DENIED_CODE) => new() { Allowed = false, ReasonCode = reasonCode };

	/// <summary>Creates a decision that lets the operation run and confirms the codes that it approved.</summary>
	/// <param name="approvedReasonCodes">The codes of <see cref="DeviceOperationContext.ApprovalReasonCodes"/> that the hook approved.</param>
	/// <param name="reasonCode">The reason code of the decision itself; <see cref="ALLOWED_CODE"/> when omitted.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="approvedReasonCodes"/> or one of its codes is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A code, or <paramref name="reasonCode"/>, is outside the grammar.</exception>
	public static ApprovalDecision Approve(IEnumerable<string> approvedReasonCodes, string reasonCode = ALLOWED_CODE) => new() { Allowed = true, ReasonCode = reasonCode, ApprovedReasonCodes = ReasonCodeList.Of(approvedReasonCodes).Items };
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The answer of an <see cref="IConnectionGuard"/> to a connection attempt: allowed or refused, with a short reason code and, for a refusal, why.
/// </summary>
/// <remarks>
/// <para>
/// <b>The reason code is not free text.</b> It has the grammar of the code of a <see cref="CommandPolicyDecision"/>: one to 64 characters of lowercase ASCII letters and digits, starting with a letter, with a single <c>.</c>,
/// <c>-</c> or <c>_</c> between two runs of them, and a code outside that grammar is refused with an <see cref="ArgumentException"/> when the decision is created. The code of a refusal is the only thing the refusal tells the
/// caller (it is in the fixed message of the exception the client raises), so a guard cannot put a host, a user name or a secret into an exception or a log by accident.
/// </para>
/// <para>
/// The client itself refuses with the code <c>guard.failed</c> when a guard throws or answers <see langword="null"/>. <see cref="ALLOWED_CODE"/> is the code that <see cref="Allow"/> uses and the default of
/// <see cref="ReasonCode"/>; a refusal always names its own code, which <see cref="Deny"/> requires. How the refusal reaches the caller is decided by <see cref="Refusal"/>.
/// </para>
/// <para>
/// The members are init-only and the type is not positional, so a member can be added in a later release without breaking a caller that creates or copies decisions.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record ConnectionGuardDecision
{
	/// <summary>The reason code that <see cref="Allow"/> uses, and the default of <see cref="ReasonCode"/>: <c>guard.allowed</c>.</summary>
	public const string ALLOWED_CODE = "guard.allowed";

	/// <summary>Gets whether the connection attempt may be made.</summary>
	/// <value><see langword="true"/> to let the attempt run; <see langword="false"/> to refuse it.</value>
	public required bool Allowed { get; init; }

	/// <summary>Gets the reason code of the decision.</summary>
	/// <value>A code inside the grammar described on <see cref="ConnectionGuardDecision"/>; <see cref="ALLOWED_CODE"/> by default. A decision that refuses names its own code (<see cref="Deny"/> requires one).</value>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value being set is outside the grammar; the message does not repeat it.</exception>
	public string ReasonCode
	{
		get;
		init => field = ReasonCodes.Check(value);
	} = ALLOWED_CODE;

	/// <summary>Gets why the attempt is refused.</summary>
	/// <value><see cref="ConnectionRefusal.Busy"/> by default. It is read only when <see cref="Allowed"/> is <see langword="false"/>.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value being set is not a defined <see cref="ConnectionRefusal"/>.</exception>
	public ConnectionRefusal Refusal
	{
		get;
		init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), "The connection refusal is not defined.");
	}

	/// <summary>Creates a decision that lets the attempt run.</summary>
	/// <returns>The decision, with the reason code <see cref="ALLOWED_CODE"/>.</returns>
	public static ConnectionGuardDecision Allow() => new() { Allowed = true };

	/// <summary>Creates a decision that refuses the attempt.</summary>
	/// <param name="reasonCode">The reason code, which is all the refusal tells the caller.</param>
	/// <param name="refusal">Why the attempt is refused, which decides the exception the client raises; <see cref="ConnectionRefusal.Busy"/> when omitted.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is outside the grammar.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="refusal"/> is not a defined <see cref="ConnectionRefusal"/>.</exception>
	public static ConnectionGuardDecision Deny(string reasonCode, ConnectionRefusal refusal = ConnectionRefusal.Busy) => new() { Allowed = false, ReasonCode = reasonCode, Refusal = refusal };
}

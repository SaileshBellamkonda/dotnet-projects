// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// One rule of the policy engine: the conditions a request must meet, and what the engine does with a request that meets them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Conditions.</b> A rule has up to six conditions, and a <c>TypedOperationRule</c> two more, and a condition that is empty is not a condition. A request meets a rule when it meets every condition that the rule has; a condition that lists several values is met when any one of them matches.
/// </para>
/// <list type="bullet">
/// <item><description><see cref="Roles"/>: the actor of the call has one of the roles (compared exactly, case included). The actor is asserted by the caller and not verified, so a rule on a role is as strong as the code that names the actor; a call with no actor has no role.</description></item>
/// <item><description><see cref="DeviceTypes"/>: the base device type of the device, for example <c>cisco_ios</c>, compared without regard to case. It is the key of the platform and the same over every session protocol, so a rule for <c>cisco_ios</c> applies in a domain that reaches the device over SSH and in one that reaches it over Telnet alike. A name with a protocol suffix is not a device type and matches nothing.</description></item>
/// <item><description><see cref="Sites"/>: a pattern that is searched for in the host of the device. A site is a part of the network, named by the host names it holds.</description></item>
/// <item><description><see cref="Operations"/>: the operation of the call, the member of the client that was called.</description></item>
/// <item><description><see cref="Access"/>: what the call does to the device. A call that does not say counts as a write.</description></item>
/// <item><description><see cref="Commands"/>: a pattern that is searched for in a command or a configuration line, with the white space around it trimmed. A rule with this condition is judged for each command of a request on its own; a rule without it is judged for the request as a whole, whatever the commands are, and applies to a request that has no command as well.</description></item>
/// </list>
/// <para>
/// <b>Precedence.</b> Of the rules that a command meets, the stricter effect wins whatever the specificity: <see cref="PolicyEffect.Deny"/> wins over <see cref="PolicyEffect.RequireApproval"/>, which wins over <see cref="PolicyEffect.Allow"/>. An allowance never lifts a denial or a request for approval,
/// however many conditions it has, and an exception to a denial cannot be written (the owner may choose a specificity override later). The specificity of a rule is the number of kinds of condition it has (a rule that lists three commands has one), and it only picks the reason code among the rules of the
/// winning effect: the most specific rule first, then the code that sorts first. The decision is a function of the set of rules that match, never of their order in the list. A request with several commands is as restricted as its most restricted command. A request that no rule matches gets
/// <see cref="PolicyEngineOptions.DefaultEffect"/>, an allowance unless the options say otherwise, so a rule that allows changes nothing under the default: to write a list of what is allowed, set the default effect to <see cref="PolicyEffect.Deny"/> and add rules that allow.
/// </para>
/// <para>
/// <b>Patterns.</b> A pattern is a regular expression that runs on the linear-time engine (<see cref="System.Text.RegularExpressions.RegexOptions.NonBacktracking"/>), so a crafted command or host cannot make it run long; a lookaround, a back reference, an atomic group or a conditional is refused. A pattern is searched for anywhere in the text, so anchor it with
/// <c>^</c> and <c>$</c> to match the whole text. A pattern may have at most <see cref="PolicyEngineOptions.MaxPatternLength"/> characters. The patterns are checked when the host starts, with fixed messages that name the rule and the pattern by position and never quote it, because a pattern can name a host or hold a secret.
/// </para>
/// <para>
/// <b>Where a rule applies.</b> The same rules judge the commands of a request at the preflight of the client, which sees the members that send a command of the caller (<see cref="DeviceOperationKind.SendCommand"/>, <see cref="DeviceOperationKind.SendCommands"/>,
/// <see cref="DeviceOperationKind.SendConfig"/> and <see cref="DeviceOperationKind.GetConfig"/> with a command of the caller), and the exact text of every write of a session at the write gate, whatever the operation is. A rule on any other operation
/// (<see cref="DeviceOperationKind.TransferFile"/>, <see cref="DeviceOperationKind.Execute"/>, <see cref="DeviceOperationKind.Open"/>) therefore applies only at the gate, and a rule on <see cref="DeviceOperationKind.TestConnection"/> or
/// <see cref="DeviceOperationKind.DetectDeviceType"/> never applies, because the engine writes the text of those itself and neither the preflight nor the gate asks about it. The gate judges every write the same way, with the text it has: a write with no text
/// (a save) is judged as the empty text, the text of a commit is its comment, and the text of an upload is its direction and remote path, so a list of what is allowed (the default effect of a denial and rules that allow) refuses them unless a rule allows them too. A rule on an operation guards that operation only: the same text sent through another operation is not guarded by it.
/// A rule that sends a write for approval is allowed at the gate only when the approval of its code was given for the call, which no hook has done for a call that no policy judged first: such a write is always refused on the paths where nobody asked (the commands of a caller-defined operation, of a session that
/// was opened by hand, and an upload).
/// </para>
/// <para>
/// <b>Typed operations.</b> An operation of an endpoint protocol is of the kind <see cref="DeviceOperationKind.Management"/>, so a rule that lists the kinds of the command line does not match it. To hold the devices read-only, deny on
/// <see cref="Access"/> and not on <see cref="Operations"/>: <c>Access = { DeviceOperationAccess.Write, DeviceOperationAccess.Control }</c>.
/// The experimental <c>TypedOperationRule</c> adds conditions on the protocol and the name of such an operation.
/// </para>
/// <para>
/// <b>What does not apply.</b> A rule on a role applies to an actor that has the role and never to an anonymous caller, because a caller without an actor has no role, a rule that denies included: to restrict an anonymous caller, set <see cref="PolicyEngineOptions.DefaultEffect"/> to
/// <see cref="PolicyEffect.Deny"/>. A device type with a protocol suffix, or one that is mistyped, matches no device, so the rule is silently inert: use the base key of the platform. Patterns are unanchored searches.
/// </para>
/// <para>
/// <b>Reason code.</b> The code a decision of the rule carries, with the grammar of <see cref="CommandPolicyDecision.ReasonCode"/>: it is the only thing the refusal tells the caller and the audit records, so it never quotes the command. A rule without a code uses
/// <c>policy.denied</c> or <c>policy.approval-required</c>.
/// </para>
/// <para>
/// A class and not a record, so that nothing prints the patterns by accident.
/// </para>
/// </remarks>
public class PolicyRule
{
	/// <summary>Gets or sets what the engine does with a request that meets the conditions of the rule.</summary>
	/// <value>The effect; <see langword="null"/> until it is set, and a rule without an effect fails the validation of the options.</value>
	public PolicyEffect? Effect { get; set; }

	/// <summary>Gets or sets the reason code of a decision of the rule.</summary>
	/// <value>A code inside the grammar of <see cref="CommandPolicyDecision.ReasonCode"/>, or <see langword="null"/> (the default) for the code of the effect.</value>
	public string? ReasonCode { get; set; }

	/// <summary>Gets the roles of which the actor of the call must have one.</summary>
	/// <value>A list of roles, empty by default (no condition); never <see langword="null"/>. Roles are compared exactly.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> Roles { get; } = [];

	/// <summary>Gets the base device types the device must have one of.</summary>
	/// <value>A list of base device types such as <c>cisco_ios</c>, empty by default (no condition); never <see langword="null"/>. Names are compared without regard to case.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> DeviceTypes { get; } = [];

	/// <summary>Gets the patterns of which the host of the device must match one.</summary>
	/// <value>A list of patterns, empty by default (no condition); never <see langword="null"/>.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> Sites { get; } = [];

	/// <summary>Gets the operations of which the call must be one.</summary>
	/// <value>A list of operations, empty by default (no condition); never <see langword="null"/>.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<DeviceOperationKind> Operations { get; } = [];

	/// <summary>Gets what the call may do to the device for the rule to apply to it.</summary>
	/// <value>A list of <see cref="DeviceOperationAccess.Read"/>, <see cref="DeviceOperationAccess.Write"/>, <see cref="DeviceOperationAccess.Control"/> and <see cref="DeviceOperationAccess.Subscribe"/>, empty by default (no condition); never <see langword="null"/>.</value>
	/// <remarks>
	/// <para>
	/// A typed operation says what it does, and matches a rule that lists that access. A call of the command line says nothing (<see cref="DeviceOperationAccess.Unspecified"/>): it matches a rule that lists
	/// <see cref="DeviceOperationAccess.Write"/>, and no other, unless its kind is one that is known to read (<see cref="DeviceOperationKind.GetConfig"/>, <see cref="DeviceOperationKind.TestConnection"/> or
	/// <see cref="DeviceOperationKind.DetectDeviceType"/>). A rule on writes therefore refuses a show command too.
	/// </para>
	/// <para>
	/// A session that a caller holds is of the kind <see cref="DeviceOperationKind.Open"/> at the write gate for everything that is sent through it, so it counts as a write. A configuration read with a command of the caller is of the kind
	/// <see cref="DeviceOperationKind.GetConfig"/> and counts as a read, so guard such a command with a rule on <see cref="Commands"/>.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<DeviceOperationAccess> Access { get; } = [];

	/// <summary>Gets the patterns of which a command or a configuration line must match one.</summary>
	/// <value>A list of patterns, empty by default (no condition); never <see langword="null"/>.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> Commands { get; } = [];
}

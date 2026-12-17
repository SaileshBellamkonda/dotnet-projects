// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What is recorded about one operation of the client: what was done to which device, by which route, when, for how long, and how it ended.
/// </summary>
/// <remarks>
/// <para>
/// <b>No free text, by construction.</b> The event has no member that can hold a command, an output, a configuration line, the message of an exception or a secret: its members are a time, an enumeration for the kind
/// of the operation, an enumeration for the outcome, an optional enumeration for the classification of a failure, three
/// numbers (the port, the count of lines and the sequence), one flag (whether the call was a dry run), a duration, the
/// five strings that name the device and the route to it (the host, the device type,
/// the identity, the credential domain and the transport), and two strings that are bounded by a grammar: the actor and the reason code. The five come from the target of the call and the configuration of the domain, never from the device. A failure is recorded as its classification
/// (<see cref="FailureKind"/>), never its message. So "no secrets" holds without a filter, and a sink needs no scrubbing. (The host and the identity name a device; treat the trail as you treat an inventory.)
/// </para>
/// <para>
/// <b>The two bounded strings.</b> <see cref="Actor"/> is the one text that a caller supplies: the identifier of the actor that the call was made for (<see cref="OperationActor.Id"/>), which is validated when the actor is created (1 to 128 characters,
/// no control character, no white space at either end) and is asserted by the caller, not verified; the roles of the actor are not recorded. <see cref="ReasonCode"/> is set only on a <see cref="AuditOutcome.Denied"/> event and
/// can only hold a reason code of the grammar of the decisions of policies, hooks and gates (lowercase letters and digits with single separators, at most 64 characters), so it cannot carry free text either; a value outside the grammar is refused when it is set.
/// </para>
/// <para>
/// <b>A dry run is an operation of its kind, and says so.</b> A call that plans and does not write (<see cref="CommandOptions.DryRun"/>, <see cref="ConfigOptions.DryRun"/>) is recorded like any other call of its kind, as a successful one with the count of its commands, and
/// <see cref="IsDryRun"/> is set on its event, so a reader of the trail tells a plan from a change by the event alone. The flag is the only difference: the outcomes, the sequence and the intent event of a domain that fails closed are those of any call.
/// </para>
/// <para>
/// <b>Typed operations.</b> <see cref="Protocol"/>, <see cref="OperationName"/> and <see cref="Access"/> describe an operation of a management protocol and are empty for the operations of the command line. The hash chain of a signing sink ignores these three members until its next chain format, so a sink author must not assume that they are signed.
/// </para>
/// <para>
/// <b>Sequence.</b> <see cref="Sequence"/> is assigned from one counter of the container when the event is created, so it is unique among the events that the clients of one container write, whatever their credential domain, and it
/// increases in the order in which the events were created. It is not the order in which a sink receives them (the sinks are called concurrently), and it can have gaps: a sink that needs the order sorts by it, and a sink that needs a chain keeps its own index.
/// </para>
/// <para>
/// The members are init-only and the type is not positional, so a member can be added in a later release without breaking a caller that creates or copies events. A consumer treats an enumeration value it does not
/// know as it would an unknown value.
/// </para>
/// </remarks>
public sealed record AuditEvent
{
	/// <summary>Gets the time the operation started.</summary>
	/// <value>The UTC time from the <see cref="TimeProvider"/> of the client; add <see cref="Duration"/> for the time it ended.</value>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>Gets the operation.</summary>
	/// <value>The client member that was called.</value>
	public required DeviceOperationKind Kind { get; init; }

	/// <summary>Gets the resolved host of the device.</summary>
	/// <value>The host name or address the connection used.</value>
	public required string Host { get; init; }

	/// <summary>Gets the resolved TCP port.</summary>
	/// <value>A port from 1 to 65535.</value>
	public required int Port { get; init; }

	/// <summary>Gets the resolved device type.</summary>
	/// <value>The registry key of the platform, for example <c>linux</c>.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the identity of the device.</summary>
	/// <value>The device key of the target when it has one, otherwise <c>host:port</c>; see <see cref="DeviceOperationContext.Identity"/>.</value>
	public required string Identity { get; init; }

	/// <summary>Gets the credential domain of the client.</summary>
	/// <value>The service key the client was registered under, or <see langword="null"/> for the default domain.</value>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the name of the session protocol of the credential domain that made the call.</summary>
	/// <value><c>ssh</c>, <c>telnet</c>, the name of a transport a plugin adds, or <see langword="null"/> when it is not known.</value>
	public string? TransportName { get; init; }

	/// <summary>Gets the number of command or configuration lines the call carried.</summary>
	/// <value>Zero for an operation that sends none; see <see cref="DeviceOperationContext.CommandCount"/>. The lines themselves are not recorded.</value>
	public int CommandCount { get; init; }

	/// <summary>Gets whether the caller asked for a dry run: no text of the caller was written to the device.</summary>
	/// <value>
	/// <see langword="true"/> when the call ran with <see cref="CommandOptions.DryRun"/> or <see cref="ConfigOptions.DryRun"/>: the checks and the write gate ran as for a real send and no text of the caller was written to the device. It is set on every event of
	/// such a call, whatever its <see cref="Outcome"/> (a refusal and a failure included) and including the <see cref="AuditOutcome.Started"/> event of a domain that fails closed; <see langword="false"/> for every other call, and the default.
	/// </value>
	public bool IsDryRun { get; init; }

	/// <summary>Gets the key of the protocol that carried a typed operation.</summary>
	/// <value>A protocol key (see <see cref="DeviceOperationContext.Protocol"/>), or <see langword="null"/> for an operation of the command line. Bounded by its grammar, never free text. Not covered by the chain of a signing sink until the next chain format: do not assume it is signed.</value>
	/// <exception cref="ArgumentException">The value being set is not a protocol key; the message does not repeat it.</exception>
	public string? Protocol
	{
		get;
		init => field = value is null ? null : ProtocolKeys.Require(value, nameof(Protocol));
	}

	/// <summary>Gets the name of a typed operation.</summary>
	/// <value>The <see cref="DeviceOperationContext.OperationName"/> of the call, or <see langword="null"/>. Bounded by its grammar, never free text. Not covered by the chain of a signing sink until the next chain format: do not assume it is signed.</value>
	/// <exception cref="ArgumentException">The value being set is outside the grammar of operation names; the message does not repeat it.</exception>
	public string? OperationName
	{
		get;
		init => field = value is null ? null : OperationNames.Check(value);
	}

	/// <summary>Gets the kind of access that a typed operation declared.</summary>
	/// <value>The <see cref="DeviceOperationContext.Access"/> of the call, or <see langword="null"/> when it was left <see cref="DeviceOperationAccess.Unspecified"/>. Not covered by the chain of a signing sink until the next chain format: do not assume it is signed.</value>
	public DeviceOperationAccess? Access { get; init; }

	/// <summary>Gets how the operation ended.</summary>
	/// <value><see cref="AuditOutcome.Succeeded"/>, <see cref="AuditOutcome.Failed"/>, <see cref="AuditOutcome.Denied"/> for a refusal by governance, or <see cref="AuditOutcome.Started"/> for the event that precedes the operation when the audit fails closed.</value>
	public required AuditOutcome Outcome { get; init; }

	/// <summary>Gets the classification of the failure.</summary>
	/// <value>
	/// The <see cref="NetTillerFailureKind"/> of the first NetTiller failure in the exception that ended the operation, or the category that a failure classifier of the container (<see cref="IFailureClassifier"/>) gives an
	/// exception that is not a NetTiller failure; <see langword="null"/> when the operation succeeded, was denied (the reason is <see cref="ReasonCode"/>), has not begun, or ended with an exception that nothing classifies (a refusal by a filter of the host, a cancellation). Never the message.
	/// </value>
	public NetTillerFailureKind? FailureKind { get; init; }

	/// <summary>Gets the number of the event.</summary>
	/// <value>A positive number from one counter of the container, or zero for an event that was not created by a client (the default of an event that a test or a sink creates). See the remarks of the type.</value>
	public long Sequence { get; init; }

	/// <summary>Gets the actor that the call was made for.</summary>
	/// <value>The <see cref="OperationActor.Id"/> of the <see cref="DeviceOperationContext.Actor"/> of the call, or <see langword="null"/> when the caller is anonymous. Asserted by the caller and not verified.</value>
	public string? Actor { get; init; }

	/// <summary>Gets why governance refused the operation.</summary>
	/// <value>
	/// The reason code of the first refusal of the call (a command policy, an approval hook or a session write gate) on an event whose <see cref="Outcome"/> is <see cref="AuditOutcome.Denied"/>, for example <c>policy.failed</c>
	/// or <c>approval.timeout</c>; <see langword="null"/> on every other event. A code outside the grammar of reason codes is refused when it is set (<see cref="ArgumentException"/>), so the member cannot hold free text.
	/// </value>
	/// <exception cref="ArgumentException">The code set is not a reason code: 1 to 64 characters of lowercase ASCII letters and digits, starting with a letter, with a single <c>.</c>, <c>-</c> or <c>_</c> between two runs of them.</exception>
	public string? ReasonCode
	{
		get;
		init => field = value is null ? null : ReasonCodes.Check(value);
	}

	/// <summary>Gets how long the operation took.</summary>
	/// <value>The time from <see cref="Timestamp"/> to the end of the operation, measured with the <see cref="TimeProvider"/> of the client.</value>
	public required TimeSpan Duration { get; init; }
}

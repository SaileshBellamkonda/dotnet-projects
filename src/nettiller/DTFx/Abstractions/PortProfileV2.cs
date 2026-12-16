// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Describes how one platform reports the state of an interface and how it changes it, as plain data: the commands that read the state, the lines that shut the interface down and bring it back, and the patterns that read the output.
/// </summary>
/// <param name="StatusCommand">The command template that shows the state of one interface. It contains <see cref="INTERFACE_PLACEHOLDER"/>, and its output is what the state patterns and <see cref="NamePattern"/> read.</param>
/// <param name="DiagnosticCommands">The read-only command templates that collect evidence about one interface; the first is <paramref name="StatusCommand"/>.</param>
/// <param name="ShutdownCommands">The lines that shut an interface down (administratively), in the order they are sent. Empty for a platform that is diagnosed and never changed.</param>
/// <param name="NoShutdownCommands">The lines that bring an interface back up (administratively), in the order they are sent.</param>
/// <param name="AdminDownPatterns">The patterns that say the interface is administratively down.</param>
/// <param name="OperUpPatterns">The patterns that say the interface is administratively up and its link is up.</param>
/// <param name="ErrDisabledPatterns">The patterns that say the platform disabled the interface itself (an error-disabled port).</param>
/// <param name="NotFoundPatterns">The patterns that say the device has no such interface, or did not accept the command.</param>
/// <remarks>
/// <para>
/// The data a worker's driver registry holds for a platform, as the port profile activity (<see cref="INetTillerCommandActivities.GetPortProfileV2Async"/>) returns it: strings, flags and lists of strings, nothing an orchestration history
/// cannot hold and nothing that is compiled. It mirrors the port-state profile of a platform descriptor of the device library member for member, so a platform that a host or a plug-in registers takes part in the port-down
/// orchestration without a change to the orchestration.
/// </para>
/// <para>
/// A command is a template with one placeholder, <see cref="INTERFACE_PLACEHOLDER"/>, that the orchestration replaces by the name of the interface (a plain, ordinal replacement; nothing is evaluated). The orchestration checks the name
/// against a strict grammar before it reaches a template, so a command never carries anything but a validated interface name. A pattern is the text of a regular expression that the orchestration compiles itself with the linear-time
/// engine, anchors at every line, the invariant culture, and no match timeout, because an orchestration body is replayed and must reach the same decision every time; a backreference, a lookaround, an atomic group, a balancing group
/// and a conditional are therefore not supported. State patterns are matched case-sensitively and <see cref="ManagementInterfacePatterns"/> ignoring case. A state is only ever reported from a positive match: output that matches none of the
/// patterns is unknown.
/// </para>
/// </remarks>
/// <seealso cref="PortProfileResultV2"/>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record PortProfileV2(
	string StatusCommand,
	IReadOnlyList<string> DiagnosticCommands,
	IReadOnlyList<string> ShutdownCommands,
	IReadOnlyList<string> NoShutdownCommands,
	IReadOnlyList<string> AdminDownPatterns,
	IReadOnlyList<string> OperUpPatterns,
	IReadOnlyList<string> ErrDisabledPatterns,
	IReadOnlyList<string> NotFoundPatterns)
{
	/// <summary>The token that stands for the name of the interface in a command template.</summary>
	public const string INTERFACE_PLACEHOLDER = "{interface}";

	/// <summary>
	/// Gets the patterns that say the interface is administratively up and its link is down.
	/// </summary>
	/// <value>
	/// Empty by default, which means that the platform never reports a link that is down. A pattern here must not match the output of a link that is up: when both match, the state is unknown.
	/// </value>
	public IReadOnlyList<string> OperDownPatterns { get; init; } = [];

	/// <summary>
	/// Gets the patterns for the names of the management interface of the platform, which carries the session and must not be bounced by mistake.
	/// </summary>
	/// <value>Patterns matched ignoring case against the interface name, and only for this platform. Empty by default.</value>
	public IReadOnlyList<string> ManagementInterfacePatterns { get; init; } = [];

	/// <summary>Gets the pattern that reads the full name of the interface from the output of <see cref="StatusCommand"/>.</summary>
	/// <value>A pattern with a group called <c>name</c>, or <see langword="null"/> (the default) when the status output of the platform does not lead with the interface name.</value>
	public string? NamePattern { get; init; }

	/// <summary>Gets whether a change on this platform must be committed to take effect.</summary>
	/// <value><see langword="false"/> by default: the lines take effect as they are entered.</value>
	public bool CommitAfter { get; init; }

	/// <summary>Gets whether the candidate configuration of the platform is shared between sessions (Junos, PAN-OS), so that a commit can commit the pending, unrelated change of someone else too.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool SharedCandidate { get; init; }

	/// <summary>Gets whether remediation on this platform needs an interface name that explicitly matches an allow pattern (Linux, where an interface may be the one that carries the session).</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool RequiresExplicitAllow { get; init; }

	/// <summary>Gets whether the commands and the state patterns of this profile are trusted enough to send a change.</summary>
	/// <value><see langword="true"/> (the default); <see langword="false"/> for a platform whose link-state commands are not verified against a real device: the diagnosis still runs, but remediation is refused.</value>
	public bool SupportsRemediation { get; init; } = true;

	/// <summary>Gets whether a status read that prints nothing at all means that the device has no such interface.</summary>
	/// <value>
	/// <see langword="false"/> by default: output that is empty or only white space is unknown, because a read that printed nothing proves nothing. <see langword="true"/> for a platform whose status command filters the listing
	/// by the name of the interface (MikroTik RouterOS), where the empty reply is the one answer a missing interface gives. Output that was cut at the limit stays unknown whatever this says.
	/// </value>
	public bool EmptyReplyIsNotFound { get; init; }

	/// <summary>Gets the device types that the descriptor's profile does not apply to although they resolve to its platform.</summary>
	/// <value>
	/// Empty by default. Informational: the worker has already applied it when it looked the profile up for the device type of the request (a device type that is excluded is answered with no profile), so the
	/// orchestration does not read it. It is carried so that the data mirrors the descriptor member for member.
	/// </value>
	public IReadOnlyList<string> ExceptDeviceTypes { get; init; } = [];
}

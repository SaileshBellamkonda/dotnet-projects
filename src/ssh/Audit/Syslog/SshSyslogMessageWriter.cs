// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Writes audit events as syslog messages.
/// </summary>
/// <remarks>
/// <para>
/// The priority is the facility times 8 plus the severity: 6 for <see cref="SshAuditOutcome.Success"/>, 5 for
/// <see cref="SshAuditOutcome.Failure"/> and 4 for <see cref="SshAuditOutcome.Denied"/>. The timestamp is the time of
/// the event in UTC with six fraction digits, further ones cut. The message identifier is the type of the event. A
/// character of a header field outside U+0021 to U+007E is written as <c>?</c>, and a field is cut to its limit.
/// </para>
/// <para>
/// The structured data holds, in this order, with <c>N</c> the enterprise number:
/// </para>
/// <list type="bullet">
/// <item><description><c>meta</c>: <c>sequenceId</c>;</description></item>
/// <item><description>
/// <c>event@N</c>: <c>outcome</c> and, where the event has them, <c>connection</c>, <c>user</c>, <c>remote</c>,
/// <c>local</c>, <c>method</c>, <c>fingerprint</c>, <c>action</c>, <c>target</c>, <c>reason</c> (the disconnect code),
/// <c>kex</c>, <c>host-key</c>, <c>cipher-c2s</c>, <c>cipher-s2c</c>, <c>mac-c2s</c>, <c>mac-s2c</c>,
/// <c>compression-c2s</c>, <c>compression-s2c</c>, and <c>shortened="true"</c> when a value was cut;
/// </description></item>
/// <item><description><c>properties@N</c>: the properties of the event, when it has any;</description></item>
/// <item><description>
/// <c>chain@N</c>: <c>sequence</c>, <c>previous</c> and <c>digest</c>, the last two in base64, when a link is given.
/// </description></item>
/// </list>
/// <para>
/// Control characters in any value are escaped as <c>SshPeerText.ForLog</c> does, then <c>"</c>, <c>\</c> and <c>]</c>
/// with a backslash. The message part is the byte order mark and, in UTF-8, the type, the outcome and, where known,
/// <c>user=</c> and <c>target=</c>.
/// </para>
/// <para>
/// Specification: RFC 5424 sections 6 and 7.3; RFC 5425 section 4.3.1.
/// </para>
/// </remarks>
public sealed class SshSyslogMessageWriter
{
	/// <summary>Initializes a new instance of the <see cref="SshSyslogMessageWriter"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <see cref="SshSyslogOptions.EnterpriseNumber"/> is not set or another setting cannot be used.
	/// </exception>
	public SshSyslogMessageWriter(SshSyslogOptions options) => throw new NotImplementedException();

	/// <summary>Writes one event.</summary>
	/// <param name="auditEvent">The event.</param>
	/// <param name="chain">Its place in the chain, or <see langword="null"/> when no chain is kept.</param>
	/// <param name="sequenceId">The number of the message, from 1, so that a collector sees loss.</param>
	/// <returns>The message, without the framing of a transport.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="sequenceId"/> is less than 1.</exception>
	public byte[] Write(SshAuditEvent auditEvent, SshAuditChainLink? chain, int sequenceId) => throw new NotImplementedException();
}

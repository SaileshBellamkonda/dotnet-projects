// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Numbers events and links each to the one before it, so that a change or a removal shows.
/// </summary>
/// <remarks>
/// <para>
/// The digest of an event is SHA-256 over its canonical encoding followed by the digest of the event before, which is
/// empty for the first. The canonical encoding is, in the data types of the SSH protocol:
/// </para>
/// <list type="number">
/// <item><description><c>uint64</c> sequence number;</description></item>
/// <item><description><c>string</c> type;</description></item>
/// <item><description><c>string</c> time in UTC as <c>yyyy-MM-ddTHH:mm:ss.fffffffZ</c>;</description></item>
/// <item><description><c>byte</c> outcome;</description></item>
/// <item><description>
/// for connection identifier, user name, remote end point, local end point, method, key fingerprint, action and target,
/// in that order: <c>boolean</c> present and, when present, <c>string</c> value, an end point as the text its
/// <c>ToString</c> gives;
/// </description></item>
/// <item><description>
/// <c>boolean</c> algorithms present and, when present, <c>string</c> key exchange, <c>string</c> host key,
/// <c>string</c> cipher client to server, <c>string</c> cipher server to client, the two MAC names each as
/// <c>boolean</c> present and <c>string</c>, <c>string</c> compression client to server and <c>string</c> compression
/// server to client;
/// </description></item>
/// <item><description><c>boolean</c> disconnect reason present and, when present, <c>uint32</c> code;</description></item>
/// <item><description>
/// <c>uint32</c> number of properties and, in ordinal order of the names, <c>string</c> name and <c>string</c> value.
/// </description></item>
/// </list>
/// <para>
/// An instance is safe to call from several threads at once, and every event gets a predecessor of its own.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5 (the data types); the chain is GoldBull design.
/// </para>
/// </remarks>
public sealed class SshAuditChain
{
	/// <summary>Initializes a new instance of the <see cref="SshAuditChain"/> class.</summary>
	/// <param name="resumeFrom">The head of the chain to go on from; <see langword="null"/> starts a new one.</param>
	public SshAuditChain(SshAuditChainHead? resumeFrom = null) => throw new NotImplementedException();

	/// <summary>Gets the newest point of the chain.</summary>
	/// <value><see langword="null"/> before the first event of a new chain.</value>
	public SshAuditChainHead? Head => throw new NotImplementedException();

	/// <summary>Gives an event the next sequence number and links it.</summary>
	/// <param name="auditEvent">The event. A sequence number it has is replaced.</param>
	/// <returns>A copy of the event with its sequence number, and its link.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	public SshAuditRecord Append(SshAuditEvent auditEvent) => throw new NotImplementedException();
}

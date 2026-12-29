// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Audit;

/// <summary>
/// One thing that happened and that a reviewer may need to know.
/// </summary>
/// <remarks>
/// <para>
/// An event never holds a password, a passphrase, a private key, a one-time code or channel data. A command line is
/// recorded as it was sent, so it holds whatever the user typed into it.
/// </para>
/// <para>
/// Text from a peer is held as it was received, control characters included, and is untrusted. A sink escapes it for
/// the format it writes. An instance is immutable and can be kept and shared between threads.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshAuditEvent
{
	/// <summary>Gets the kind of event.</summary>
	/// <value>
	/// One of <see cref="SshAuditEventTypes"/>, or <c>name@domain</c> for an event of a plug-in; printable US-ASCII, at
	/// most 32 characters.
	/// </value>
	public required string Type { get; init; }

	/// <summary>Gets the sequence number.</summary>
	/// <value>
	/// Rises by 1 with each event, over all connections, starting at 1; it is 0 until a recorder sets it. The audit
	/// library hands the events to each sink in this order. Without it, events of different connections can reach a sink
	/// out of order.
	/// </value>
	public long Sequence { get; init; }

	/// <summary>Gets the time it happened.</summary>
	/// <value>In UTC.</value>
	public required DateTimeOffset Time { get; init; }

	/// <summary>Gets how it ended.</summary>
	/// <value>Success, failure or denial.</value>
	public required SshAuditOutcome Outcome { get; init; }

	/// <summary>Gets the identifier of the connection.</summary>
	/// <value>
	/// Tells the connections of one process apart; it is not the session identifier of the key exchange.
	/// <see langword="null"/> for an event that belongs to no connection.
	/// </value>
	public string? ConnectionId { get; init; }

	/// <summary>Gets the user, or for an administration action the one who carried it out.</summary>
	/// <value><see langword="null"/> before a user name is known.</value>
	public string? UserName { get; init; }

	/// <summary>Gets the address the peer connected from, or was reached at.</summary>
	/// <value>That of the carrier.</value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets the local address.</summary>
	/// <value>That of the carrier.</value>
	public EndPoint? LocalEndPoint { get; init; }

	/// <summary>Gets the authentication method.</summary>
	/// <value>For an authentication event, such as <c>publickey</c>.</value>
	public string? Method { get; init; }

	/// <summary>Gets the fingerprint of the key that was offered or shown.</summary>
	/// <value>
	/// <c>SHA256:</c> and the SHA-256 digest in base64 without padding; <see langword="null"/> when no key is involved.
	/// </value>
	public string? KeyFingerprint { get; init; }

	/// <summary>Gets what was asked for.</summary>
	/// <value>
	/// Such as the operation on a file, the action a policy decided on or the administration action;
	/// <see langword="null"/> when <see cref="Type"/> says it all.
	/// </value>
	public string? Action { get; init; }

	/// <summary>Gets what it was asked for on.</summary>
	/// <value>
	/// Such as a command line, a subsystem or channel type name, a path, a forwarding destination or the session an
	/// administrator acted on.
	/// </value>
	public string? Target { get; init; }

	/// <summary>Gets the algorithms a key exchange agreed on.</summary>
	/// <value>For a key exchange result.</value>
	public SshNegotiatedAlgorithms? Algorithms { get; init; }

	/// <summary>Gets the reason of a disconnect.</summary>
	/// <value>For a disconnect.</value>
	public SshDisconnectReason? DisconnectReason { get; init; }

	/// <summary>Gets further named values, such as a byte count or the number of events that were lost.</summary>
	/// <value>Empty by default. The same rules on secrets and peer text apply to names and values.</value>
	public IReadOnlyDictionary<string, string> Properties { get; init; } = ReadOnlyDictionary<string, string>.Empty;
}

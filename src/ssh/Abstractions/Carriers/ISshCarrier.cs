// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Carriers;

/// <summary>
/// A connected carrier: the byte stream an SSH connection runs on.
/// </summary>
/// <remarks>
/// <para>
/// A carrier is any ordered, reliable stream of bytes in both directions: a TCP connection, a tunnel, or one of those
/// with more layers on it. SSH is the same over all of them, and a carrier never replaces host key verification.
/// </para>
/// <para>
/// It delivers every byte in order, and a read can return fewer bytes than were asked for. Whatever message boundaries
/// a layer has carry no meaning. A read returns zero bytes when the peer closed, and a lost connection throws
/// <see cref="Models.SshDisconnectedException"/>, as <see cref="ISshDuplex"/> says. Where the carrier cannot end one direction
/// on its own, <see cref="ISshDuplex.CompleteWritesAsync"/> only flushes what was written.
/// </para>
/// <para>
/// Whoever is handed a carrier to run SSH on owns it and disposes it. Disposing it closes the layers under it too. One
/// reader and one writer can use it at the same time.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public interface ISshCarrier : ISshDuplex
{
	/// <summary>Gets the address of the other end.</summary>
	/// <value>
	/// As far as the carrier knows it: <see langword="null"/> behind a proxy or a tunnel, which does not learn it.
	/// Behind a relay whose header a layer trusts, the address the header gives. A network address is an
	/// <see cref="IPEndPoint"/>, to which limits and lists per address apply; a carrier over something else gives its own
	/// kind. The libraries treat an IPv4-mapped IPv6 address as its IPv4 address in lists, limits, lockout and policy.
	/// Audit records hold it.
	/// </value>
	EndPoint? RemoteEndPoint { get; }

	/// <summary>Gets the address of this end.</summary>
	/// <value><see langword="null"/> when the carrier does not know it.</value>
	EndPoint? LocalEndPoint { get; }
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A connection that can be given up without telling the peer, and that says how far it is and why it ended.
/// </summary>
/// <remarks>
/// <para>
/// A connection that ends with a disconnect message says that this side ends it on purpose. Dropping it says nothing:
/// the carrier is closed, and the peer sees a lost transport. The connections of the libraries have this contract.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1; RFC 8308 section 3.3.
/// </para>
/// </remarks>
public interface ISshDroppableConnection : ISshConnection
{
	/// <summary>Gets a value indicating whether the connection has ended.</summary>
	/// <value>
	/// <see langword="true"/> from the moment the end began, which is before any channel of the connection fails or
	/// closes because of it.
	/// </value>
	bool IsEnded { get; }

	/// <summary>Gets what ended the connection.</summary>
	/// <value>
	/// <see langword="null"/> while it has not ended. A lost transport has the reason
	/// <see cref="SshDisconnectReason.ConnectionLost"/> and nothing sent by the peer; a disconnect message of the peer has
	/// <see cref="SshDisconnect.SentByPeer"/> set.
	/// </value>
	SshDisconnect? Disconnection { get; }

	/// <summary>Gets a value indicating whether windows bound what is sent on the channels.</summary>
	/// <value><see langword="false"/> when both sides agreed to leave out channel flow control.</value>
	bool IsFlowControlled { get; }

	/// <summary>Ends the connection without a disconnect message. Dropping one that has ended does nothing.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the carrier is closed.</returns>
	ValueTask DropAsync();
}

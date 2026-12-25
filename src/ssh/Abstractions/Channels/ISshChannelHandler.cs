// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Serves the channels of one type that the peer opens.
/// </summary>
/// <remarks>
/// <para>
/// A registered instance is shared and called for many channels at once; a running handler does not hold back other
/// channels. An open of a type with no handler is refused with
/// <see cref="SshChannelOpenFailureReason.UnknownChannelType"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.1.
/// </para>
/// </remarks>
public interface ISshChannelHandler
{
	/// <summary>Gets the channel type the handler serves.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string ChannelType { get; }

	/// <summary>Answers an open and serves the channel.</summary>
	/// <param name="request">The open. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">Cancelled when the connection ends.</param>
	/// <returns>
	/// A <see cref="ValueTask"/> that completes when the handler is done with the channel, which is then closed.
	/// Completing without having accepted refuses the open.
	/// </returns>
	/// <exception cref="SshChannelOpenException">
	/// Thrown before accepting to refuse with a reason and a description. Any other exception before accepting also
	/// refuses the open, and one thrown afterwards closes the channel; neither ends the connection.
	/// </exception>
	ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default);
}

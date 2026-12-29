// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Handles one kind of request that the peer sends on channels of one type.
/// </summary>
/// <remarks>
/// <para>
/// The requests of one channel are handled one at a time, in the order they arrive, so that replies keep that order.
/// A request no handler takes is answered with failure. A registered instance is shared between channels.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.4.
/// </para>
/// </remarks>
public interface ISshChannelRequestHandler
{
	/// <summary>Gets the channel type whose requests are handled.</summary>
	/// <value>The channel type name. It does not change.</value>
	string ChannelType { get; }

	/// <summary>Gets the request name that is handled.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string RequestName { get; }

	/// <summary>Handles a request.</summary>
	/// <param name="channel">The channel it arrived on.</param>
	/// <param name="request">The request, whose data is untrusted.</param>
	/// <param name="cancellationToken">Cancelled when the channel or the connection ends.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> for success. An exception is answered
	/// with failure and does not end the connection. No answer is sent when none was wanted.
	/// </returns>
	ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default);
}

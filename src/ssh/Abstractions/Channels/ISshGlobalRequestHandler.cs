// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Handles one kind of global request that the peer sends.
/// </summary>
/// <remarks>
/// <para>
/// A registered instance is shared and can be running for several requests at once; the libraries send the replies in
/// the order of the requests. A request no handler takes is answered with failure.
/// </para>
/// <para>
/// Specification: RFC 4254 section 4.
/// </para>
/// </remarks>
public interface ISshGlobalRequestHandler
{
	/// <summary>Gets the request name that is handled.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string RequestName { get; }

	/// <summary>Handles a request.</summary>
	/// <param name="connection">The connection it arrived on.</param>
	/// <param name="request">The request, whose data is untrusted.</param>
	/// <param name="cancellationToken">Cancelled when the connection ends.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the reply. An exception is answered with failure and does not end
	/// the connection. No reply is sent when none was wanted.
	/// </returns>
	ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default);
}

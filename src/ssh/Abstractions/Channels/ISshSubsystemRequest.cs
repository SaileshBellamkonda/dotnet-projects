// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A subsystem the peer asks to start on a session, not yet answered.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public interface ISshSubsystemRequest
{
	/// <summary>Gets the connection the request came on.</summary>
	/// <value>The connection.</value>
	ISshConnection Connection { get; }

	/// <summary>Answers the request with success and hands over the session channel. It can be called once.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the channel, whose <see cref="ISshChannel.Stream"/> carries the
	/// subsystem's protocol.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when the request was already accepted.</exception>
	ValueTask<ISshChannel> AcceptAsync(CancellationToken cancellationToken = default);
}

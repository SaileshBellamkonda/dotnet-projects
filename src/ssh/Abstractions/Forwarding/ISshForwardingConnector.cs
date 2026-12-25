// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// Connects to the targets of one forwarding protocol.
/// </summary>
/// <remarks>
/// <para>
/// The libraries connect for a peer only after the policies have allowed the target. An instance is shared and safe to
/// call from several threads at once.
/// </para>
/// <para>
/// A host does not start with a connector whose <see cref="ProtocolName"/> is that of no registered protocol, since
/// nothing would ever use it. A listener factory can stand without one, as that of X11 forwarding does.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
public interface ISshForwardingConnector
{
	/// <summary>Gets the name of the protocol it connects for.</summary>
	/// <value>The <see cref="ISshForwardingProtocol.Name"/>. It does not change.</value>
	string ProtocolName { get; }

	/// <summary>Connects to a target.</summary>
	/// <param name="target">
	/// The target. A name the libraries resolved for the policies is given as that address, so that what is connected to is
	/// what was judged.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is also cancelled when
	/// the configured connect time runs out.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns and disposes. A failure of
	/// the call refuses the channel as not connected, without telling the peer why.
	/// </returns>
	ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default);
}

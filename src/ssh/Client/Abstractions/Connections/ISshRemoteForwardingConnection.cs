// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A connection of a client on which the application can have the server listen for it.
/// </summary>
/// <remarks>
/// <para>
/// The connections of <see cref="ISshClient"/> are of this kind. The package of a forwarding protocol offers calls of
/// its own over it, which an application uses in place of this one. A forwarded channel that the server opens is taken
/// only for a forwarding asked for here, and its target is reached with the forwarding connector registered for the
/// protocol.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
public interface ISshRemoteForwardingConnection : ISshConnection
{
	/// <summary>Has the server listen and forwards each of its connections to a target on this side.</summary>
	/// <param name="protocolName">The <see cref="ISshForwardingProtocol.Name"/> of a protocol added to the client.</param>
	/// <param name="binding">Where the server is to listen; port 0 lets it choose one.</param>
	/// <param name="target">The place to connect to on this side.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. A forwarding that the server
	/// makes after the wait was cancelled is cancelled again.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the forwarding, which the caller disposes.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the client has no protocol and connector of the name.</exception>
	/// <exception cref="SshException">Thrown when the server refuses the forwarding.</exception>
	ValueTask<ISshRemoteForwarding> ForwardRemoteAsync(
		string protocolName,
		SshForwardingEndpoint binding,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken = default);
}

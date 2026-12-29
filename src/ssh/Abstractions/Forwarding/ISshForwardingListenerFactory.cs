// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// Creates the listeners of one forwarding protocol.
/// </summary>
/// <remarks>
/// <para>
/// The libraries listen for a peer only after the policies have allowed the binding. A server gives a name as the
/// address its policies judged, so that nothing resolves it again; the empty address and <c>localhost</c> are given as
/// they are. An instance is shared and safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// </remarks>
public interface ISshForwardingListenerFactory
{
	/// <summary>Gets the name of the protocol it listens for.</summary>
	/// <value>The <see cref="ISshForwardingProtocol.Name"/>. It does not change.</value>
	string ProtocolName { get; }

	/// <summary>Starts listening.</summary>
	/// <param name="binding">The place to listen on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the listener, which the caller owns and disposes. A failure of
	/// the call answers the request with failure.
	/// </returns>
	ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default);
}

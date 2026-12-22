// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Asks for X11 forwarding on a session.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.1.
/// </para>
/// </remarks>
public static class SshX11ChannelExtensions
{
	/// <summary>
	/// Asks the server to forward the connections of X programs of this session to a display, before the shell or
	/// command of the session is started.
	/// </summary>
	/// <param name="session">A session channel of a client that has X11 forwarding added.</param>
	/// <param name="display">The display that the programs are connected to.</param>
	/// <param name="singleConnection">Whether only the first connection is served.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the server refuses.</returns>
	public static ValueTask<bool> RequestX11ForwardingAsync(
		this ISshChannel session,
		ISshX11Display display,
		bool singleConnection = false,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

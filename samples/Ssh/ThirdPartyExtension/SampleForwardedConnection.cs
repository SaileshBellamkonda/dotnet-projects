// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// A forwarded connection over a TCP socket, which it owns.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="socket">The connected socket.</param>
/// <param name="originator">Where the connection came from, when it was accepted.</param>
internal sealed class SampleForwardedConnection(Socket socket, SshForwardingEndpoint? originator = null) : ISshForwardedConnection
{
	/// <inheritdoc/>
	public Stream Stream { get; } = new NetworkStream(socket, ownsSocket: true);

	/// <inheritdoc/>
	public SshForwardingEndpoint? Originator { get; } = originator;

	/// <inheritdoc/>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		socket.Shutdown(SocketShutdown.Send);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => Stream.DisposeAsync();
}

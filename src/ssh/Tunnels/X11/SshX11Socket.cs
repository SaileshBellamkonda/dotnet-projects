// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>A connection to a display, or of a program to the display a server listens for.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshX11Socket(Socket socket, SshForwardingEndpoint? originator) : ISshForwardedConnection
{
	private readonly NetworkStream _stream = new(socket, ownsSocket: true);

	public Stream Stream => _stream;

	public SshForwardingEndpoint? Originator => originator;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		socket.Shutdown(SocketShutdown.Send);

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync() => _stream.DisposeAsync();
}

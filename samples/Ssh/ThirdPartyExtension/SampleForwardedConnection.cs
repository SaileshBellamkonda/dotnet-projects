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
internal sealed class SampleForwardedConnection : ISshForwardedConnection
{
	private readonly Socket _socket;
	private readonly NetworkStream _stream;

	/// <summary>Initializes a new instance of the <see cref="SampleForwardedConnection"/> class.</summary>
	/// <param name="socket">The connected socket.</param>
	/// <param name="originator">Where the connection came from, when it was accepted.</param>
	public SampleForwardedConnection(Socket socket, SshForwardingEndpoint? originator = null)
	{
		_socket = socket;
		_stream = new NetworkStream(socket, ownsSocket: true);
		Originator = originator;
	}

	/// <inheritdoc/>
	public Stream Stream => _stream;

	/// <inheritdoc/>
	public SshForwardingEndpoint? Originator { get; }

	/// <inheritdoc/>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		_socket.Shutdown(SocketShutdown.Send);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _stream.DisposeAsync();
}

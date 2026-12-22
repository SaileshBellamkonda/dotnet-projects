// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// A TCP listener of the sample forwarding protocol.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SampleForwardingListener : ISshForwardingListener
{
	private readonly TcpListener _listener;

	/// <summary>Initializes a new instance of the <see cref="SampleForwardingListener"/> class and starts listening.</summary>
	/// <param name="address">The address to listen on.</param>
	/// <param name="binding">The place that was asked for; port 0 takes a free port.</param>
	public SampleForwardingListener(IPAddress address, SshForwardingEndpoint binding)
	{
		_listener = new TcpListener(address, binding.Port);
		_listener.Start();
		Binding = binding with { Port = ((IPEndPoint)_listener.LocalEndpoint).Port };
	}

	/// <inheritdoc/>
	public SshForwardingEndpoint Binding { get; }

	/// <inheritdoc/>
	public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
	{
		Socket socket = await _listener.AcceptSocketAsync(cancellationToken).ConfigureAwait(false);
		SshForwardingEndpoint? originator = socket.RemoteEndPoint is IPEndPoint remote
			? new SshForwardingEndpoint(remote.Address.ToString(), remote.Port)
			: null;
		return new SampleForwardedConnection(socket, originator);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_listener.Dispose();
		return ValueTask.CompletedTask;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// Connects to the targets of the sample forwarding protocol over TCP.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SampleForwardingConnector : ISshForwardingConnector
{
	/// <inheritdoc/>
	public string ProtocolName => SampleNames.FORWARDING_PROTOCOL;

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns the socket and disposes it.")]
	public async ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
	{
		Socket socket = new(SocketType.Stream, ProtocolType.Tcp);
		try
		{
			await socket.ConnectAsync(target.Address, target.Port, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			socket.Dispose();
			throw;
		}

		return new SampleForwardedConnection(socket);
	}
}

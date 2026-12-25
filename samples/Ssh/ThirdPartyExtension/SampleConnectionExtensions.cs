// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// What an application asks a connection to do with the sample forwarding protocol.
/// </summary>
/// <remarks>
/// <para>
/// Only the channel a client opens needs a method of the sample, because the data of its open is laid out by the
/// protocol. To have the server listen, an application gives <see cref="SampleNames.FORWARDING_PROTOCOL"/> to
/// <c>ForwardRemoteAsync</c> of a client's connection.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
public static class SampleConnectionExtensions
{
	/// <summary>Opens a channel of the sample protocol to a target that the server connects to.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="target">The host and port for the server to connect to.</param>
	/// <param name="originator">The address and port the connection to be forwarded came from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open channel, which the caller owns and disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the channel.</exception>
	public static ValueTask<ISshChannel> OpenSampleForwardingAsync(
		this ISshConnection connection,
		SshForwardingEndpoint target,
		SshForwardingEndpoint originator,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		SampleForwardingProtocol protocol = new();
		SshChannelOptions options = new() { Data = protocol.EncodeChannelOpen(new SshForwardingOpen(target, originator)) };

		return connection.OpenChannelAsync(protocol.DirectChannelType, options, cancellationToken);
	}
}

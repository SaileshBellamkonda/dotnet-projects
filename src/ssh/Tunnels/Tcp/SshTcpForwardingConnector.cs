// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Connects to the targets of TCP forwarding over the network.
/// </summary>
/// <param name="logger">Where the outcome of each connect is logged; <see langword="null"/> logs nothing.</param>
/// <remarks>
/// <para>
/// <c>AddTcpForwarding</c> registers one. A consumer replaces or wraps it to reach targets another way. A target that is
/// a name is resolved here, and its addresses are tried in turn; a server gives the address its policies judged.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
public sealed class SshTcpForwardingConnector(ILogger<SshTcpForwardingConnector>? logger = null) : ISshForwardingConnector, ISshUserScoped
{
	/// <inheritdoc/>
	public string ProtocolName => SshTcpForwardingProtocol.PROTOCOL_NAME;

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when the target has no address or no port.</exception>
	/// <exception cref="SocketException">Thrown when the target cannot be connected.</exception>
	public async ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(target.Address, nameof(target));
		ArgumentOutOfRangeException.ThrowIfLessThan(target.Port, 1, nameof(target));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(target.Port, IPEndPoint.MaxPort, nameof(target));

		using Activity? span = SshTcpForwardingTelemetry.StartConnect();

		try
		{
			Socket socket = await OpenAsync(target, cancellationToken).ConfigureAwait(false);
			SshTcpForwardingTelemetry.CountAttempt(SshTcpForwardingTelemetry.TARGET, span, failure: null);
			SshTcpForwardingLog.Connected(logger);

			return new SshTcpForwardedConnection(socket, SshTcpForwardingTelemetry.TARGET);
		}
		catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
		{
			SshTcpForwardingTelemetry.CountAttempt(SshTcpForwardingTelemetry.TARGET, span, exception);
			SshTcpForwardingLog.ConnectFailed(logger, SshTcpForwardingTelemetry.ErrorType(exception));

			throw;
		}
	}

	private static async Task<Socket> OpenAsync(SshForwardingEndpoint target, CancellationToken cancellationToken)
	{
		IPAddress[] addresses = IPAddress.TryParse(target.Address, out IPAddress? literal)
			? [literal]
			: await Dns.GetHostAddressesAsync(target.Address, cancellationToken).ConfigureAwait(false);
		SocketException? failure = null;

		foreach (IPAddress address in addresses)
		{
			Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

			try
			{
				await socket.ConnectAsync(new IPEndPoint(address, target.Port), cancellationToken).ConfigureAwait(false);

				return socket;
			}
			catch (SocketException exception)
			{
				socket.Dispose();
				failure = exception;
			}
			catch
			{
				socket.Dispose();

				throw;
			}
		}

		throw failure ?? new SocketException((int)SocketError.HostNotFound);
	}
}

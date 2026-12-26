// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Listens on TCP for forwarding.
/// </summary>
/// <remarks>
/// <para>
/// The empty address listens on every address family, <c>0.0.0.0</c> on all IPv4 addresses, <c>::</c> on all IPv6
/// addresses, <c>localhost</c> on the loopback addresses of every family, and <c>127.0.0.1</c> or <c>::1</c> on that one
/// loopback address. Port 0 takes a free port, which the binding of the listener names.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// </remarks>
public sealed class SshTcpForwardingListenerFactory : ISshForwardingListenerFactory, ISshUserScoped
{
	// A free port of one address family can be taken in another.
	private const int PORT_ATTEMPTS = 16;

	/// <inheritdoc/>
	public string ProtocolName => SshTcpForwardingProtocol.PROTOCOL_NAME;

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when the binding has no address value or a port out of range.</exception>
	/// <exception cref="SocketException">Thrown when the binding cannot be listened on.</exception>
	public async ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(binding.Address, nameof(binding));
		ArgumentOutOfRangeException.ThrowIfNegative(binding.Port, nameof(binding));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(binding.Port, IPEndPoint.MaxPort, nameof(binding));

		(IPAddress[] addresses, bool anyOfThem) = await AddressesAsync(binding.Address, cancellationToken).ConfigureAwait(false);

		for (int attempt = 1; ; attempt++)
		{
			try
			{
				(List<Socket> sockets, int port) = Bind(addresses, binding.Port, anyOfThem);

				return new SshTcpForwardingListener(sockets, binding with { Port = port });
			}
			catch (SocketException exception) when (binding.Port == 0 && attempt < PORT_ATTEMPTS && exception.SocketErrorCode == SocketError.AddressAlreadyInUse)
			{
				// The port was free in the first family and not in the next: take another.
			}
		}
	}

	// The addresses of a binding, and whether it is enough that some of them can be listened on.
	private static async Task<(IPAddress[] Addresses, bool AnyOfThem)> AddressesAsync(string address, CancellationToken cancellationToken)
	{
		if (address.Length == 0)
		{
			return ([IPAddress.Any, IPAddress.IPv6Any], true);
		}

		if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase))
		{
			return ([IPAddress.Loopback, IPAddress.IPv6Loopback], true);
		}

		if (IPAddress.TryParse(address, out IPAddress? literal))
		{
			return ([literal.IsIPv4MappedToIPv6 ? literal.MapToIPv4() : literal], false);
		}

		return (await Dns.GetHostAddressesAsync(address, cancellationToken).ConfigureAwait(false), false);
	}

	private static (List<Socket> Sockets, int Port) Bind(IPAddress[] addresses, int port, bool anyOfThem)
	{
		List<Socket> sockets = [];
		SocketException? missing = null;

		try
		{
			foreach (IPAddress address in addresses)
			{
				Socket? socket = null;

				try
				{
					socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

					if (address.AddressFamily == AddressFamily.InterNetworkV6)
					{
						socket.DualMode = false;
					}

					// Windows would let another program take the same port on a narrower address.
					if (OperatingSystem.IsWindows())
					{
						socket.ExclusiveAddressUse = true;
					}

					socket.Bind(new IPEndPoint(address, port));
					socket.Listen();
					port = ((IPEndPoint)socket.LocalEndPoint!).Port;
					sockets.Add(socket);
				}
				catch (SocketException exception) when (anyOfThem
					&& exception.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.AddressNotAvailable)
				{
					// A machine without one of the families listens on the other.
					socket?.Dispose();
					missing = exception;
				}
				catch
				{
					socket?.Dispose();

					throw;
				}
			}

			return sockets.Count > 0 ? (sockets, port) : throw missing ?? new SocketException((int)SocketError.HostNotFound);
		}
		catch
		{
			sockets.ForEach(static socket => socket.Dispose());

			throw;
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshTcpForwardingListenerFactory;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshTcpForwardingListenerFactory).GetHashCode(StringComparison.Ordinal);
}

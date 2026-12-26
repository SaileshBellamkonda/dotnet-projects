// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Listens for the X programs of a session on the loopback address, at the TCP port of the first free display.
/// </summary>
/// <remarks>
/// <para>
/// Every account of the computer can reach such a port. What keeps them off the display is the cookie, which the client
/// checks on each connection. The displays tried are <see cref="SshX11ForwardingOptions.DisplayOffset"/> and the 999
/// after it.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public sealed class SshX11ListenerFactory : ISshForwardingListenerFactory, ISshUserScoped
{
	/// <summary>The protocol name under which the listener factory is registered and policies are asked.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string PROTOCOL_NAME = "x11";

	private const int DISPLAYS_TRIED = 1000;

	private readonly int _offset;

	/// <summary>Initializes a new instance of the <see cref="SshX11ListenerFactory"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">Thrown when the display offset is out of range.</exception>
	public SshX11ListenerFactory(SshX11ForwardingOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentOutOfRangeException.ThrowIfNegative(options.DisplayOffset, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.DisplayOffset, SshX11Names.LAST_DISPLAY, nameof(options));
		_offset = options.DisplayOffset;
	}

	/// <inheritdoc/>
	public string ProtocolName => PROTOCOL_NAME;

	/// <inheritdoc/>
	/// <remarks>
	/// The address of <paramref name="binding"/> is not used: the listener is on the IPv4 loopback address only. A port of
	/// 6000 or more is the first one tried. The binding of the returned listener holds the port taken.
	/// </remarks>
	/// <exception cref="IOException">Thrown when no display number is free.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener that is returned owns the socket.")]
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		int first = binding.Port >= SshX11Names.FIRST_PORT ? binding.Port : SshX11Names.FIRST_PORT + _offset;
		int last = Math.Min(first + DISPLAYS_TRIED - 1, ushort.MaxValue);
		SocketException? taken = null;

		for (int port = first; port <= last; port++)
		{
			Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

			try
			{
				// Windows lets another socket share a port unless this one says that it may not.
				if (OperatingSystem.IsWindows())
				{
					socket.ExclusiveAddressUse = true;
				}

				socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
				socket.Listen();

				return ValueTask.FromResult<ISshForwardingListener>(
					new Listener(socket, new SshForwardingEndpoint(IPAddress.Loopback.ToString(), port)));
			}
			catch (SocketException exception) when (exception.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
			{
				socket.Dispose();
				taken = exception;
			}
			catch
			{
				socket.Dispose();

				throw;
			}
		}

		throw new IOException("No display number is free.", taken);
	}

	private sealed class Listener(Socket socket, SshForwardingEndpoint binding) : ISshForwardingListener
	{
		public SshForwardingEndpoint Binding => binding;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the connection.")]
		public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
		{
			while (true)
			{
				Socket accepted = await socket.AcceptAsync(cancellationToken).ConfigureAwait(false);

				try
				{
					accepted.NoDelay = true;

					if (accepted.RemoteEndPoint is IPEndPoint from)
					{
						return new SshX11Socket(accepted, new SshForwardingEndpoint(from.Address.ToString(), from.Port));
					}
				}
				catch (SocketException)
				{
					// One that was reset while it waited is left.
				}

				accepted.Dispose();
			}
		}

		public ValueTask DisposeAsync()
		{
			socket.Dispose();

			return ValueTask.CompletedTask;
		}
	}
}

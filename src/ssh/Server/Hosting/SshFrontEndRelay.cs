// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>The relay of a front end process: every carrier gets a connection of its own to the server's feed.</summary>
/// <remarks>
/// <para>
/// The front end, a web server or a listener of its own, holds no key and decides nothing. The SSH connection is end to
/// end between the client and the server, so the front end can delay or end it but cannot log anyone in. It refuses to
/// run as root.
/// </para>
/// <para>The socket is that of the manual page unix(7).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public sealed class SshFrontEndRelay : ISshCarrierRelay
{
	private readonly SshFrontEndRelayOptions _options;

	/// <summary>Initializes a new instance of the <see cref="SshFrontEndRelay"/> class.</summary>
	/// <param name="options">Where the server's feed is.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshFrontEndRelay(SshFrontEndRelayOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
	}

	/// <inheritdoc />
	/// <exception cref="PlatformNotSupportedException">Thrown on a system other than Linux and Windows.</exception>
	/// <exception cref="SocketException">Thrown when the feed cannot be reached.</exception>
	public async Task RelayAsync(ISshCarrier carrier, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(carrier);

		await using (carrier.ConfigureAwait(false))
		{
			if (OperatingSystem.IsWindows())
			{
				await ServeWindowsAsync(carrier, cancellationToken).ConfigureAwait(false);

				return;
			}

			if (!OperatingSystem.IsLinux())
			{
				throw new PlatformNotSupportedException("The front end relay runs on Linux and Windows.");
			}

			if (Environment.IsPrivilegedProcess)
			{
				throw new InvalidOperationException("A front end may not run as root: it reads what clients send.");
			}

			await ServeAsync(carrier, cancellationToken).ConfigureAwait(false);
		}
	}

	[SupportedOSPlatform("windows")]
	private async Task ServeWindowsAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		if (SshWindowsFeedConnector.IsPrivileged())
		{
			throw new InvalidOperationException("A front end may not run as SYSTEM or as an administrator: it reads what clients send.");
		}

		(NamedPipeClientStream stream, SafePipeHandle handle) =
			await SshWindowsFeedConnector.ConnectAsync(_options.SocketPath, cancellationToken).ConfigureAwait(false);

		try
		{
			await SshFrontEndHeader.WriteAsync(stream, carrier.RemoteEndPoint, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await stream.DisposeAsync().ConfigureAwait(false);

			throw;
		}

		SshCarrierRelay relay = SshCarrierRelay.OverPipe(carrier, stream, handle);

		await using (relay.ConfigureAwait(false))
		{
			await relay.WaitForEndAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[SupportedOSPlatform("linux")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the socket, and the relay the stream.")]
	private async Task ServeAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		NetworkStream stream;

		try
		{
			await socket.ConnectAsync(new UnixDomainSocketEndPoint(_options.SocketPath), cancellationToken).ConfigureAwait(false);

			if (SshFeedPeer.UserOf(socket) != _options.ServerUserId)
			{
				throw new InvalidOperationException("The feed is not the server's: another user listens on it.");
			}

			stream = new NetworkStream(socket, ownsSocket: true);
			await SshFrontEndHeader.WriteAsync(stream, carrier.RemoteEndPoint, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			socket.Dispose();

			throw;
		}

		SshCarrierRelay relay = SshCarrierRelay.Over(carrier, stream);

		await using (relay.ConfigureAwait(false))
		{
			await relay.WaitForEndAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}

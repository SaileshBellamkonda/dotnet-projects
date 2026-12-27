// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>Accepts the connections of one front end on a Unix domain socket.</summary>
/// <remarks>
/// <para>The socket belongs to the front end alone, and a peer of another user is closed before anything is read.</para>
/// <para>The socket is that of the manual page unix(7).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshFrontEndListener(Socket listening, string path, uint frontEnd, int maximum, ILogger? logger) : ISshServerListener
{
	private readonly Socket _socket = listening;
	private readonly CancellationTokenSource _disposed = new();
	private int _open;

	public EndPoint? LocalEndPoint { get; } = new UnixDomainSocketEndPoint(path);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Whoever takes the carrier owns it.")]
	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);

		while (true)
		{
			Socket accepted;

			try
			{
				accepted = await _socket.AcceptAsync(either.Token).ConfigureAwait(false);
			}
			catch (Exception exception) when (_disposed.IsCancellationRequested
				&& exception is OperationCanceledException or SocketException or ObjectDisposedException)
			{
				throw new ObjectDisposedException(nameof(SshFrontEndListener), exception);
			}

			SshFrontEndCarrier? carrier = Take(accepted);

			if (carrier is not null)
			{
				return carrier;
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (_disposed.IsCancellationRequested)
		{
			return;
		}

		await _disposed.CancelAsync().ConfigureAwait(false);
		_socket.Dispose();
		File.Delete(path);

		// An accept after this fails as one of a disposed listener does.
		_disposed.Dispose();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier owns the socket, and whoever takes it the carrier.")]
	private SshFrontEndCarrier? Take(Socket accepted)
	{
		uint peer;

		try
		{
			peer = SshFeedPeer.UserOf(accepted);
		}
		catch (SocketException)
		{
			accepted.Dispose();

			return null;
		}

		if (peer != frontEnd)
		{
			SshServerLog.FeedPeerRefused(logger);
			accepted.Dispose();

			return null;
		}

		if (Interlocked.Increment(ref _open) > maximum)
		{
			_ = Interlocked.Decrement(ref _open);
			SshServerLog.FeedLimitReached(logger, maximum);
			accepted.Dispose();

			return null;
		}

		return new SshFrontEndCarrier(accepted, peer, () => Interlocked.Decrement(ref _open));
	}
}

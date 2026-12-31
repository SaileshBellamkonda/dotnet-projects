// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Protocol.Packets;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class CarrierServer
{
	// The fields of the open, RFC 4254 section 7.2: the host and port to connect to, then the address of the originator.
	private static (string Host, int Port) ParseTarget(ReadOnlySpan<byte> data)
	{
		SshDataReader reader = new(data);
		string host = reader.ReadText();
		return (host, (int)reader.ReadUInt32());
	}

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed", Justification = "The disposal of the target is what ends an upstream copy that is still running after its time.")]
	private static async Task ForwardAsync(LibraryChannel channel, string host, int port, CancellationToken cancellationToken = default)
	{
		using TcpClient target = new();
		try
		{
			await target.ConnectAsync(host, port, cancellationToken);
		}
		catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException)
		{
			await ServerChannel.TryCloseAsync(channel, 1, CancellationToken.None);
			return;
		}

		NetworkStream stream = target.GetStream();

		// A real server ends what it forwards when the connection that asked for it ends.
		_ = channel.Connection.Closed.ContinueWith(
			static (_, state) => EndForwarding((Socket)state!),
			target.Client,
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);
		Task upstream = Task.Run(() => ForwardUpstreamAsync(channel, target.Client, stream, cancellationToken), CancellationToken.None);

		try
		{
			byte[] buffer = new byte[8192];
			int read;
			while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
			{
				if (!await ServerChannel.TryWriteAsync(channel, buffer.AsMemory(0, read), cancellationToken))
				{
					break;
				}
			}
		}
		catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
		{
			_ = ex;
		}

		await ServerChannel.TryCloseAsync(channel, 0, CancellationToken.None);
		_ = await Task.WhenAny(upstream, Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel, of the connection or of the target ends the copy, however it shows.")]
	private static async Task ForwardUpstreamAsync(LibraryChannel channel, Socket target, NetworkStream stream, CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[8192];
		try
		{
			int read;
			while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken)) > 0)
			{
				await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
			}

			target.Shutdown(SocketShutdown.Send);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	private static void EndForwarding(Socket target)
	{
		try
		{
			target.Shutdown(SocketShutdown.Both);
		}
		catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
		{
			// The forwarding ended on its own before the connection did.
			_ = ex;
		}
	}

	/// <summary>Serves a <c>direct-tcpip</c> channel.</summary>
	private sealed class ForwardGate(CarrierServer server) : ISshChannelHandler
	{
		public string ChannelType => "direct-tcpip";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			(string host, int port) = ParseTarget(request.Data.Span);
			_ = server.ChannelsOf(request.Connection);
			_ = Interlocked.Increment(ref server._channelRequests);
			server._forwardRequests.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{host}:{port}"));
			LibraryChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

			// An allowed target is served until it or the client ends; a refused one is accepted and ended at once.
			Task forwarding = server._options.ForwardAllowed(host, port)
				? ForwardAsync(channel, host, port, server._stopping)
				: ServerChannel.TryCloseAsync(channel, 1, CancellationToken.None);
			await channel.Closed.ConfigureAwait(false);
			await forwarding.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}
}

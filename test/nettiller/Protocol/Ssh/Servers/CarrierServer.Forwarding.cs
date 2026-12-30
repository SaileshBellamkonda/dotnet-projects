// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Threading.Channels;

using FxSsh;
using FxSsh.Services;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class CarrierServer
{
	private void OnForwardRequested(TcpRequestArgs args, Task connectionEnded)
	{
		_ = Interlocked.Increment(ref _channelRequests);
		_forwardRequests.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{args.Host}:{args.Port}"));
		SessionChannel channel = args.Channel;
		if (!_options.ForwardAllowed(args.Host, args.Port))
		{
			TryClose(channel, 1);
			return;
		}

		// The handlers are attached before this method returns: the client may send the first bytes (the identification string of an SSH client) the instant the channel is open.
		Channel<byte[]> toTarget = System.Threading.Channels.Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
		channel.DataReceived += (_, data) => _ = toTarget.Writer.TryWrite(data.ToArray());
		channel.EofReceived += (_, _) => toTarget.Writer.TryComplete();
		channel.CloseReceived += (_, _) => toTarget.Writer.TryComplete();
		_ = Task.Run(() => ForwardAsync(channel, args.Host, args.Port, toTarget.Reader, connectionEnded), _shutdown.Token);
	}

	private async Task ForwardAsync(SessionChannel channel, string host, int port, ChannelReader<byte[]> fromClient, Task connectionEnded)
	{
		using TcpClient target = new();
		try
		{
			await target.ConnectAsync(host, port, _shutdown.Token);
		}
		catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException)
		{
			TryClose(channel, 1);
			return;
		}

		NetworkStream stream = target.GetStream();

		// A real server ends what it forwards when the connection that asked for it ends. FxSsh drops the messages still queued at that moment, the close of this channel among them.
		_ = connectionEnded.ContinueWith(
			static (_, state) => EndForwarding((Socket)state!),
			target.Client,
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);
		Task upstream = Task.Run(
			async () =>
			{
				try
				{
					await foreach (byte[] chunk in fromClient.ReadAllAsync(_shutdown.Token))
					{
						await stream.WriteAsync(chunk, _shutdown.Token);
					}

					target.Client.Shutdown(SocketShutdown.Send);
				}
				catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
				{
					_ = ex;
				}
			},
			_shutdown.Token);

		try
		{
			byte[] buffer = new byte[8192];
			while (true)
			{
				int read = await stream.ReadAsync(buffer, _shutdown.Token);
				if (read <= 0)
				{
					break;
				}

				TrySend(channel, buffer.AsMemory(0, read).ToArray());
			}
		}
		catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
		{
			_ = ex;
		}

		TryClose(channel, 0);
		_ = await Task.WhenAny(upstream, Task.Delay(TimeSpan.FromSeconds(2)));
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

	/// <summary>The channels one connection carries now, for <see cref="CarrierServerOptions.MaxChannelsPerConnection"/>.</summary>
	private sealed class ChannelCount
	{
		private readonly Lock _gate = new();

		private int _open;

		internal bool TryOpen(int limit)
		{
			lock (_gate)
			{
				if (_open >= limit)
				{
					return false;
				}

				_open++;
				return true;
			}
		}

		internal void Close()
		{
			lock (_gate)
			{
				if (_open > 0)
				{
					_open--;
				}
			}
		}
	}
}

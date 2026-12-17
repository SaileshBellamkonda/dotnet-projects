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
	private void StartShell(SessionChannel channel)
	{
		if (_options.RawShell)
		{
			ShellPeer peer = new(channel);
			Volatile.Write(ref _shell, peer);
			channel.DataReceived += (_, data) => peer.OnData(data);
			return;
		}

		StringBuilder line = new();
		channel.DataReceived += (_, data) =>
		{
			foreach (byte b in data.Span)
			{
				if (b is (byte)'\n' or (byte)'\r')
				{
					if (line.Length > 0)
					{
						string command = line.ToString();
						line.Clear();
						RunShellCommand(channel, command);
					}
				}
				else
				{
					_ = line.Append((char)b);
				}
			}
		};

		TrySend(channel, _options.ShellBanner + PROMPT);
	}

	private void RunShellCommand(SessionChannel channel, string command)
	{
		string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		switch (words[0])
		{
			case "exit":
				// The instant the client's disposal races with: no pause between the line and the close.
				TryClose(channel, 0);
				break;
			case "numbered" when words.Length == 2:
				_ = Task.Run(() => SendNumbered(channel, int.Parse(words[1], CultureInfo.InvariantCulture)), _shutdown.Token);
				break;
			case "utf8split":
				_ = Task.Run(() => SendSplitUtf8(channel), _shutdown.Token);
				break;
			case "silent" when words.Length == 2:
				_ = Task.Run(() => SendAfterSilence(channel, int.Parse(words[1], CultureInfo.InvariantCulture)), _shutdown.Token);
				break;
			case "flood" when words.Length == 2:
				_ = Task.Run(() => Flood(channel, long.Parse(words[1], CultureInfo.InvariantCulture), (byte)'y', closeAfterwards: false), _shutdown.Token);
				break;
			default:
				TrySend(channel, command + "\r\n" + PROMPT);
				break;
		}
	}

	private static void SendNumbered(SessionChannel channel, int count)
	{
		StringBuilder batch = new();
		for (int i = 1; i <= count; i++)
		{
			_ = batch.Append(CultureInfo.InvariantCulture, $"line {i:D7}\r\n");
			if (batch.Length >= MAX_DATA_PACKET_BYTES - 64 || i == count)
			{
				TrySend(channel, batch.ToString());
				_ = batch.Clear();
			}
		}

		TrySend(channel, "numbered done\r\n" + PROMPT);
	}

	private static void SendSplitUtf8(SessionChannel channel)
	{
		// One byte per packet: a two-byte, a three-byte and a four-byte character each cross a packet boundary.
		foreach (byte b in Encoding.UTF8.GetBytes("café € \U0001F600"))
		{
			TrySend(channel, (byte[])[b]);
		}

		TrySend(channel, "\r\n" + PROMPT);
	}

	private void SendAfterSilence(SessionChannel channel, int seconds)
	{
		try
		{
			Task.Delay(TimeSpan.FromSeconds(seconds), _shutdown.Token).GetAwaiter().GetResult();
		}
		catch (OperationCanceledException)
		{
			return;
		}

		TrySend(channel, "silent done\r\n" + PROMPT);
	}

	private static void Flood(SessionChannel channel, long total, byte fill, bool closeAfterwards)
	{
		byte[] packet = new byte[MAX_DATA_PACKET_BYTES];
		Array.Fill(packet, fill);
		long remaining = total;
		while (remaining > 0)
		{
			int count = (int)Math.Min(remaining, packet.Length);
			TrySend(channel, packet.AsMemory(0, count));
			remaining -= count;
		}

		if (closeAfterwards)
		{
			TryClose(channel, 0);
		}
	}

	/// <summary>
	/// The raw interactive shell as a peer of the transport contract: it sends bytes to the client, ends the shell, records what the client wrote, and can stop consuming it.
	/// </summary>
	internal sealed class ShellPeer(SessionChannel channel)
	{
		private readonly object _sync = new();

		private readonly List<byte> _received = [];

		private bool _paused;

		/// <summary>Sends bytes to the client in packets the server library accepts.</summary>
		/// <param name="data">The bytes.</param>
		/// <returns><see langword="true"/> when every packet was handed to the connection; <see langword="false"/> when the client is gone, in which case the rest is dropped.</returns>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Once the client has closed the connection the server library fails with whatever its disposed socket throws (a connection exception, a null reference); a peer that is cut off ignores it.")]
		internal bool Send(ReadOnlySpan<byte> data)
		{
			for (int offset = 0; offset < data.Length; offset += MAX_DATA_PACKET_BYTES)
			{
				try
				{
					channel.SendData(data.Slice(offset, Math.Min(MAX_DATA_PACKET_BYTES, data.Length - offset)).ToArray());
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					_ = ex;
					return false;
				}
			}

			return true;
		}

		/// <summary>Ends the shell the way a logout does: an end of file and a close with status zero.</summary>
		internal void Close() => TryClose(channel, 0);

		/// <summary>Stops consuming what the client writes: the server library stops reading the channel, so the window of the client fills.</summary>
		internal void PauseReading()
		{
			lock (_sync)
			{
				_paused = true;
			}
		}

		/// <summary>Consumes again.</summary>
		internal void ResumeReading()
		{
			lock (_sync)
			{
				_paused = false;
				Monitor.PulseAll(_sync);
			}
		}

		/// <summary>Gets what the client has written so far.</summary>
		/// <returns>The bytes, in order.</returns>
		internal byte[] ReceivedBytes()
		{
			lock (_sync)
			{
				return [.. _received];
			}
		}

		/// <summary>Records the data of the client; blocks the server library while reading is paused.</summary>
		/// <param name="data">The data.</param>
		internal void OnData(ReadOnlyMemory<byte> data)
		{
			lock (_sync)
			{
				while (_paused)
				{
					_ = Monitor.Wait(_sync);
				}

				_received.AddRange(data.Span);
			}
		}
	}
}

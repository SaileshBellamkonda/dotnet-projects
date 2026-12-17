// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using FxSsh.Services;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class ScpScript
{
	private sealed class Peer(ScpScript script, SessionChannel channel, string path, CancellationToken shutdown)
	{
		private readonly Queue<byte> _buffer = new();

		internal Channel<byte[]> Incoming { get; } = System.Threading.Channels.Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

		internal async Task RunAsync(bool sink)
		{
			try
			{
				await (sink ? SinkAsync() : SourceAsync());
			}
			catch (Exception ex) when (ex is OperationCanceledException or FormatException or IndexOutOfRangeException or OverflowException)
			{
				// The server stops, or the client sent something this script does not play: the channel stays as it is, and the test sees what the client made of it.
				_ = ex;
			}
		}

		private async Task SinkAsync()
		{
			if (await StartAsync())
			{
				return;
			}

			Ack();
			_ = Interlocked.Increment(ref script._ready);
			int first = await ReadByteAsync();
			if (first != 'C')
			{
				return;
			}

			string header = "C" + await ReadLineAsync();
			string[] parts = header.Split(' ', 3);
			long size = long.Parse(parts[1], CultureInfo.InvariantCulture);
			if (script.Fault == ScpFault.RefuseAfterHeader)
			{
				SendText("\u0001" + MARKER + "\n");
				Close(1);
				return;
			}

			Ack();
			byte[] data = new byte[size];
			for (long received = 0; received < size;)
			{
				int count = await ReadAsync(data, (int)received, (int)Math.Min(MAX_PACKET_BYTES, size - received));
				if (count == 0)
				{
					return;
				}

				received += count;
				if (script.Fault == ScpFault.StallAfterBytes && received >= script.StallAfterBytes)
				{
					await Task.Delay(Timeout.Infinite, shutdown);
				}
			}

			int trailer = await ReadByteAsync();
			if (trailer != 0)
			{
				return;
			}

			if (script.Fault == ScpFault.RefuseAtEnd)
			{
				SendText("\u0002" + MARKER + "\n");
				Close(1);
				return;
			}

			script.Files[path] = data;
			script.Uploads.Enqueue(new ReceivedFile(path, header, data, (byte)trailer));
			Ack();

			if (script.Fault == ScpFault.NeverClose)
			{
				await Task.Delay(Timeout.Infinite, shutdown);
			}

			// The client ends its input when the file is done; the command ends with it.
			while (await ReadByteAsync() >= 0)
			{
			}

			Close(0);
		}

		private async Task SourceAsync()
		{
			if (await StartAsync())
			{
				return;
			}

			_ = Interlocked.Increment(ref script._ready);
			if (await ReadByteAsync() != 0)
			{
				return;
			}

			if (!script.Files.TryGetValue(path, out byte[]? data))
			{
				SendText("\u0001scp: " + MARKER + ": No such file or directory\n");
				Close(1);
				return;
			}

			switch (script.Fault)
			{
				case ScpFault.BadTimeLine:
					SendText("T" + MARKER + "\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.CutHeader:
					SendText("C0644 12");
					Close(1);
					return;
				case ScpFault.DirectoryHeader:
					SendText("D0755 0 " + MARKER + "\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.BadHeader:
					SendText("C0644 " + MARKER + " name\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.LongLine:
					SendText("C" + new string('0', 5000));
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.TimeLineFirst:
					SendText("T1700000000 0 1700000000 0\n");
					if (await ReadByteAsync() != 0)
					{
						return;
					}

					if (script.HeaderGate is { } gate)
					{
						Volatile.Write(ref script._headerGateWaiting, 1);
						await gate.WaitAsync(shutdown);
					}

					break;
			}

			SendText(string.Create(CultureInfo.InvariantCulture, $"C0644 {data.Length} {Name(path)}\n"));
			if (await ReadByteAsync() != 0)
			{
				return;
			}

			int limit = script.Fault switch
			{
				ScpFault.ShortData => data.Length / 2,
				ScpFault.StallAfterBytes => Math.Min(script.StallAfterBytes, data.Length),
				_ => data.Length,
			};
			for (int offset = 0; offset < limit; offset += MAX_PACKET_BYTES)
			{
				Send(data.AsMemory(offset, Math.Min(MAX_PACKET_BYTES, limit - offset)));
			}

			if (script.Fault == ScpFault.ShortData)
			{
				Close(1);
				return;
			}

			if (script.Fault == ScpFault.StallAfterBytes)
			{
				await Task.Delay(Timeout.Infinite, shutdown);
				return;
			}

			if (script.Fault == ScpFault.RefuseAtEnd)
			{
				SendText("\u0002" + MARKER + "\n");
				Close(1);
				return;
			}

			Ack();
			if (await ReadByteAsync() != 0)
			{
				return;
			}

			if (script.Fault == ScpFault.TwoFiles)
			{
				SendText("C0644 3 other\n");
				await Task.Delay(Timeout.Infinite, shutdown);
				return;
			}

			Close(0);
		}

		// Plays the faults that happen before the protocol starts; true when the channel was handled.
		private async Task<bool> StartAsync()
		{
			switch (script.Fault)
			{
				case ScpFault.RefuseAtStart:
					SendText("\u0002" + MARKER + "\n");
					Close(1);
					return true;
				case ScpFault.GarbageAtStart:
					SendText("Welcome to " + MARKER + "\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return true;
				case ScpFault.CloseAtStart:
					Close(script.ExitStatus);
					return true;
				case ScpFault.Hold:
					await Task.Delay(Timeout.Infinite, shutdown);
					return true;
				default:
					if (script.StartGate is { } gate)
					{
						await gate.WaitAsync(shutdown);
					}

					return false;
			}
		}

		private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

		private async Task<int> ReadByteAsync()
		{
			byte[] one = new byte[1];
			return await ReadAsync(one, 0, 1) == 0 ? -1 : one[0];
		}

		private async Task<string> ReadLineAsync()
		{
			StringBuilder line = new();
			while (true)
			{
				int next = await ReadByteAsync();
				if (next is -1 or '\n')
				{
					return line.ToString();
				}

				_ = line.Append((char)next);
			}
		}

		private async Task<int> ReadAsync(byte[] target, int offset, int count)
		{
			if (_buffer.Count == 0)
			{
				try
				{
					if (!await Incoming.Reader.WaitToReadAsync(shutdown))
					{
						return 0;
					}
				}
				catch (OperationCanceledException)
				{
					return 0;
				}

				while (Incoming.Reader.TryRead(out byte[]? chunk))
				{
					foreach (byte b in chunk)
					{
						_buffer.Enqueue(b);
					}
				}
			}

			int taken = 0;
			while (taken < count && _buffer.Count > 0)
			{
				target[offset + taken++] = _buffer.Dequeue();
			}

			return taken;
		}

		private void Ack() => Send((byte[])[0]);

		private void SendText(string text) => Send(Encoding.UTF8.GetBytes(text));

		private void Send(ReadOnlyMemory<byte> data)
		{
			try
			{
				channel.SendData(data.ToArray());
			}
			catch (Exception ex) when (ex is ObjectDisposedException or IOException or InvalidOperationException or System.Net.Sockets.SocketException or FxSsh.SshConnectionException)
			{
				// The client is gone: nothing to tell it.
				_ = ex;
			}
		}

		internal void Close(uint status)
		{
			try
			{
				channel.SendEof();
				channel.SendClose(status);
			}
			catch (Exception ex) when (ex is ObjectDisposedException or IOException or InvalidOperationException or System.Net.Sockets.SocketException or FxSsh.SshConnectionException)
			{
				_ = ex;
			}
		}
	}
}

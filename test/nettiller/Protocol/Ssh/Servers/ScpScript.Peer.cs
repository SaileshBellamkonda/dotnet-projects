// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class ScpScript
{
	private sealed class Peer(ScpScript script, LibraryChannel channel, string path, CancellationToken shutdown)
	{
		private readonly Queue<byte> _buffer = new();

		internal Channel<byte[]> Incoming { get; } = System.Threading.Channels.Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

		internal async Task RunAsync(bool sink)
		{
			Task input = Task.Run(() => ReceiveAsync(shutdown), CancellationToken.None);
			try
			{
				await (sink ? SinkAsync() : SourceAsync());
			}
			catch (Exception ex) when (ex is OperationCanceledException or FormatException or IndexOutOfRangeException or OverflowException)
			{
				// The server stops, or the client sent something this script does not play: the channel stays as it is, and the test sees what the client made of it.
				_ = ex;
			}

			// Returning closes the channel, so the input is consumed to its end first.
			await input;
		}

		// Takes what the client sends as it arrives, whether or not the script reads it: a device that stops answering still consumes.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel, of the connection or of the server ends the input, however it shows.")]
		private async Task ReceiveAsync(CancellationToken cancellationToken = default)
		{
			byte[] buffer = new byte[MAX_PACKET_BYTES];
			try
			{
				int read;
				while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken)) > 0)
				{
					_ = Incoming.Writer.TryWrite(buffer.AsSpan(0, read).ToArray());
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
			finally
			{
				_ = Incoming.Writer.TryComplete();
			}
		}

		private async Task SinkAsync()
		{
			if (await StartAsync())
			{
				return;
			}

			await AckAsync();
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
				await SendTextAsync("\u0001" + MARKER + "\n");
				await CloseAsync(1);
				return;
			}

			await AckAsync();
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
				await SendTextAsync("\u0002" + MARKER + "\n");
				await CloseAsync(1);
				return;
			}

			script.Files[path] = data;
			script.Uploads.Enqueue(new ReceivedFile(path, header, data, (byte)trailer));
			await AckAsync();

			if (script.Fault == ScpFault.NeverClose)
			{
				await Task.Delay(Timeout.Infinite, shutdown);
			}

			// The client ends its input when the file is done; the command ends with it.
			while (await ReadByteAsync() >= 0)
			{
			}

			await CloseAsync(0);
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
				await SendTextAsync("\u0001scp: " + MARKER + ": No such file or directory\n");
				await CloseAsync(1);
				return;
			}

			switch (script.Fault)
			{
				case ScpFault.BadTimeLine:
					await SendTextAsync("T" + MARKER + "\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.CutHeader:
					await SendTextAsync("C0644 12");
					await CloseAsync(1);
					return;
				case ScpFault.DirectoryHeader:
					await SendTextAsync("D0755 0 " + MARKER + "\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.BadHeader:
					await SendTextAsync("C0644 " + MARKER + " name\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.LongLine:
					await SendTextAsync("C" + new string('0', 5000));
					await Task.Delay(Timeout.Infinite, shutdown);
					return;
				case ScpFault.TimeLineFirst:
					await SendTextAsync("T1700000000 0 1700000000 0\n");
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

			await SendTextAsync(string.Create(CultureInfo.InvariantCulture, $"C0644 {data.Length} {Name(path)}\n"));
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
				await SendAsync(data.AsMemory(offset, Math.Min(MAX_PACKET_BYTES, limit - offset)));
			}

			if (script.Fault == ScpFault.ShortData)
			{
				await CloseAsync(1);
				return;
			}

			if (script.Fault == ScpFault.StallAfterBytes)
			{
				await Task.Delay(Timeout.Infinite, shutdown);
				return;
			}

			if (script.Fault == ScpFault.RefuseAtEnd)
			{
				await SendTextAsync("\u0002" + MARKER + "\n");
				await CloseAsync(1);
				return;
			}

			await AckAsync();
			if (await ReadByteAsync() != 0)
			{
				return;
			}

			if (script.Fault == ScpFault.TwoFiles)
			{
				await SendTextAsync("C0644 3 other\n");
				await Task.Delay(Timeout.Infinite, shutdown);
				return;
			}

			await CloseAsync(0);
		}

		// Plays the faults that happen before the protocol starts; true when the channel was handled.
		private async Task<bool> StartAsync()
		{
			switch (script.Fault)
			{
				case ScpFault.RefuseAtStart:
					await SendTextAsync("\u0002" + MARKER + "\n");
					await CloseAsync(1);
					return true;
				case ScpFault.GarbageAtStart:
					await SendTextAsync("Welcome to " + MARKER + "\n");
					await Task.Delay(Timeout.Infinite, shutdown);
					return true;
				case ScpFault.CloseAtStart:
					await CloseAsync(script.ExitStatus);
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

		private Task<bool> AckAsync() => SendAsync((byte[])[0]);

		private Task<bool> SendTextAsync(string text) => SendAsync(Encoding.UTF8.GetBytes(text));

		private Task<bool> SendAsync(ReadOnlyMemory<byte> data) => ServerChannel.TryWriteAsync(channel, data, shutdown);

		private Task CloseAsync(uint status) => ServerChannel.TryCloseAsync(channel, status);
	}
}

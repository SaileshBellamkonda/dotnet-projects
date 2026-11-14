// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using FxSsh.Services;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The device side of SCP for the in-process server: an <c>scp -t</c> sink that stores what it is sent and an <c>scp -f</c> source that serves a dictionary of files, each of which can be made to fail
/// in the ways a real device does.
/// </summary>
/// <remarks>
/// <para>
/// The script is attached to a <see cref="CarrierServer"/> through <see cref="CarrierServerOptions.ExecHandler"/>. It plays the protocol from the other end, written from the description of the
/// protocol and not from the client under test: acknowledgement bytes, the header line, the data, the trailing zero byte. Every refusal carries <see cref="MARKER"/> in its text, so a test proves that
/// device text reaches no message. The protocol is lock-step, so the channel events of the server library are enough (nothing here depends on data that arrives after the client has gone).
/// </para>
/// </remarks>
internal sealed class ScpScript
{
	/// <summary>The text every refusal of the script carries; a message of the client must never contain it.</summary>
	internal const string MARKER = "DEVICE-TEXT-MARKER-7f3a";

	// FxSsh refuses one channel-data packet of more than about 32 KB.
	private const int MAX_PACKET_BYTES = 16 * 1024;

	private int _open;

	private int _ready;

	private int _headerGateWaiting;

	/// <summary>The ways the device can misbehave.</summary>
	internal enum ScpFault
	{
		/// <summary>The device plays the protocol correctly.</summary>
		None,

		/// <summary>The device refuses at once with a fatal error line, before the client said anything (a refused path), and ends the command.</summary>
		RefuseAtStart,

		/// <summary>A sink that accepted the start refuses the header with a warning line.</summary>
		RefuseAfterHeader,

		/// <summary>The device refuses with a fatal error line in place of the final acknowledgement or the status byte.</summary>
		RefuseAtEnd,

		/// <summary>The device answers with text that is not the protocol (a banner printed by a login script).</summary>
		GarbageAtStart,

		/// <summary>The command ends without a byte (no <c>scp</c> program); the exit status is <see cref="ScpScript.ExitStatus"/>.</summary>
		CloseAtStart,

		/// <summary>The device stops answering after <see cref="ScpScript.StallAfterBytes"/> bytes of data and keeps the channel open.</summary>
		StallAfterBytes,

		/// <summary>The device never says anything and keeps the channel open.</summary>
		Hold,

		/// <summary>A source announces a file and ends the channel after half of the data.</summary>
		ShortData,

		/// <summary>A source sends a time line before the file header.</summary>
		TimeLineFirst,

		/// <summary>A source sends the header of a directory.</summary>
		DirectoryHeader,

		/// <summary>A source sends a file header whose size is not a number.</summary>
		BadHeader,

		/// <summary>A source sends a header line that never ends.</summary>
		LongLine,

		/// <summary>A source announces a second file after the first.</summary>
		TwoFiles,
		BadTimeLine,
		CutHeader,
		NeverClose,
	}

	/// <summary>Gets the files of the device by path; an upload adds to them and a download serves from them.</summary>
	/// <value>The files.</value>
	internal ConcurrentDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the files the sink received completely, in order.</summary>
	/// <value>The uploads.</value>
	internal ConcurrentQueue<ReceivedFile> Uploads { get; } = new();

	/// <summary>Gets or sets the fault the next channels play.</summary>
	/// <value><see cref="ScpFault.None"/> by default.</value>
	internal ScpFault Fault { get; set; }

	/// <summary>Gets or sets a task that the device waits for before its first byte of the protocol: a device that is slow to start.</summary>
	/// <value><see langword="null"/> (no wait) by default. A test completes the source of the task to let the device answer.</value>
	internal Task? StartGate { get; set; }

	/// <summary>Gets or sets a task that a source waits for after the time line of <see cref="ScpFault.TimeLineFirst"/> has been acknowledged and before it sends the file header.</summary>
	/// <value><see langword="null"/> (no wait) by default.</value>
	internal Task? HeaderGate { get; set; }

	/// <summary>Gets whether a source is waiting for <see cref="HeaderGate"/>, which is after the client acknowledged the time line.</summary>
	/// <value><see langword="true"/> from the moment the source reaches the gate.</value>
	internal bool HeaderGateWaiting => Volatile.Read(ref _headerGateWaiting) != 0;

	/// <summary>Gets or sets the number of data bytes after which <see cref="ScpFault.StallAfterBytes"/> stops answering.</summary>
	/// <value>1024 by default.</value>
	internal int StallAfterBytes { get; set; } = 1024;

	/// <summary>Gets or sets the exit status of <see cref="ScpFault.CloseAtStart"/>.</summary>
	/// <value>127, the status of a shell that has no such program, by default.</value>
	internal uint ExitStatus { get; set; } = 127;

	/// <summary>Gets the number of exec channels that the server has opened and the client has not closed yet.</summary>
	/// <value>A count.</value>
	internal int OpenChannels => Volatile.Read(ref _open);

	/// <summary>Gets the number of channels that reached the first byte of the protocol (the device was ready).</summary>
	/// <value>A count.</value>
	internal int ReadyChannels => Volatile.Read(ref _ready);

	/// <summary>Handles an exec request when it is an <c>scp</c> command.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="command">The command text, as the shell of the device would receive it.</param>
	/// <param name="shutdown">Ends the script when the server stops.</param>
	/// <returns><see langword="true"/> when the command was an SCP command and the script took the channel.</returns>
	internal bool Handle(SessionChannel channel, string command, CancellationToken shutdown)
	{
		bool sink = command.StartsWith("scp -t ", StringComparison.Ordinal);
		if (!sink && !command.StartsWith("scp -f ", StringComparison.Ordinal))
		{
			return false;
		}

		string path = ShellWord(command[7..]);
		Peer peer = new(this, channel, path, shutdown);
		_ = Interlocked.Increment(ref _open);

		// The handlers are attached before this method returns: the client may send the first byte the instant the channel is open.
		channel.DataReceived += (_, data) => peer.Incoming.Writer.TryWrite(data.ToArray());
		channel.EofReceived += (_, _) => peer.Incoming.Writer.TryComplete();
		channel.CloseReceived += (_, _) =>
		{
			_ = Interlocked.Decrement(ref _open);
			_ = peer.Incoming.Writer.TryComplete();

			// A server answers the close of the client with its own, whatever the command is doing; a client that waits for it waits for the library's limit otherwise.
			peer.Close(0);
		};
		_ = Task.Run(() => peer.RunAsync(sink), CancellationToken.None);
		return true;
	}

	/// <summary>Reads one word the way a POSIX shell does: single quotes, an escaped character outside quotes.</summary>
	/// <param name="text">The text after the program and its option.</param>
	/// <returns>The word after quote removal.</returns>
	internal static string ShellWord(string text)
	{
		StringBuilder word = new();
		bool quoted = false;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (quoted)
			{
				if (c == '\'')
				{
					quoted = false;
				}
				else
				{
					_ = word.Append(c);
				}
			}
			else if (c == '\'')
			{
				quoted = true;
			}
			else if (c == '\\' && i + 1 < text.Length)
			{
				_ = word.Append(text[++i]);
			}
			else
			{
				_ = word.Append(c);
			}
		}

		return word.ToString();
	}

	/// <summary>A file the sink received.</summary>
	/// <param name="Path">The path the client named in the command.</param>
	/// <param name="Header">The header line without its line feed.</param>
	/// <param name="Content">The bytes.</param>
	/// <param name="Trailer">The byte the client sent after the data.</param>
	internal sealed record ReceivedFile(string Path, string Header, byte[] Content, byte Trailer);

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

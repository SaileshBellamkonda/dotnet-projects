// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>What a frame between the server and the process of an account says.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal enum SshUserFrame : byte
{
	/// <summary>To the process: who it works for.</summary>
	Hello = 1,

	/// <summary>To the process: start the shell or a command.</summary>
	Start = 2,

	/// <summary>To the process: bytes for a program's input.</summary>
	Input = 3,

	/// <summary>To the process: the input has ended.</summary>
	InputEnd = 4,

	/// <summary>Either way: one more block of data may be sent for a program.</summary>
	Credit = 5,

	/// <summary>To the process: the terminal changed size.</summary>
	Resize = 6,

	/// <summary>To the process: a signal.</summary>
	Signal = 7,

	/// <summary>To the process: a break.</summary>
	Break = 8,

	/// <summary>To the process: end the program and forget it.</summary>
	Close = 9,

	/// <summary>From the process: whether the program started, and what it says about its echo.</summary>
	Started = 10,

	/// <summary>From the process: output of a program.</summary>
	Output = 11,

	/// <summary>From the process: error output of a program.</summary>
	Errors = 12,

	/// <summary>From the process: whether the terminal of a program echoes now.</summary>
	Echo = 13,

	/// <summary>From the process: what became of a break.</summary>
	Broke = 14,

	/// <summary>From the process: how a program ended, after all its output.</summary>
	Exited = 15,

	/// <summary>From the process: the end of a program cannot be told.</summary>
	Failed = 16,

	/// <summary>From the process: the program is gone.</summary>
	Closed = 17,

	/// <summary>To the process: a file operation; the number of the frame is that of the request, not of a program.</summary>
	Files = 18,

	/// <summary>From the process: what a file operation gave, under the number of its request.</summary>
	FilesResult = 19,

	/// <summary>To the process: connect. The number of the frames of a socket is that of the socket, not of a program.</summary>
	Connect = 20,

	/// <summary>To the process: listen.</summary>
	Listen = 21,

	/// <summary>To the process: accept one connection of a listener.</summary>
	Accept = 22,

	/// <summary>To the process: close a listener.</summary>
	Unlisten = 23,

	/// <summary>From the process: whether a connect, a listen or an accept gave something, and its address.</summary>
	Opened = 24,

	/// <summary>Either way: bytes of a connection.</summary>
	StreamData = 25,

	/// <summary>Either way: the sender writes no more.</summary>
	StreamEnd = 26,

	/// <summary>Either way: one more block of data may be sent for a connection.</summary>
	StreamCredit = 27,

	/// <summary>To the process: close a connection.</summary>
	StreamClose = 28,

	/// <summary>To the process: write the X authority file of a listener; answered with <see cref="Opened"/>.</summary>
	Authority = 29,

	/// <summary>From the process: why it does not work for the account, before it ends.</summary>
	Refused = 30,
}

/// <summary>The frames on the channel between the server and the process of an account.</summary>
/// <remarks>
/// <para>
/// A frame is its length in four bytes, one byte for its kind, the program it is about in four bytes, then its fields.
/// Data goes in blocks of at most <see cref="BLOCK"/> bytes, and a side sends at most <see cref="WINDOW"/> blocks of a
/// program in one direction that the other side has not said it took, so that a program that is not read holds up no
/// other one. A frame that is not as written is an <see cref="IOException"/>, at either end: what an account's process
/// sends is taken as hostile.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshUserLink(Stream channel, TimeSpan? writeTime = null) : IDisposable
{
	// Each side reads without waiting for anything, so one that takes no bytes for this long is stopped or hostile.
	private static readonly TimeSpan WriteTime = TimeSpan.FromSeconds(30);

	/// <summary>The most bytes of data in one frame.</summary>
	public const int BLOCK = 32 * 1024;

	/// <summary>The most blocks of a program on their way in one direction.</summary>
	public const int WINDOW = 8;

	// A command is as long as a packet of the client, and the variables of a session are bounded well below this.
	private const int LARGEST = 1 << 21;
	private const int HEAD = sizeof(int) + 1 + sizeof(uint);

	private readonly SemaphoreSlim _writing = new(1, 1);
	private volatile bool _broken;

	/// <summary>Sends a frame whose fields a writer fills.</summary>
	/// <param name="kind">The kind.</param>
	/// <param name="program">The program, or 0.</param>
	/// <param name="fields">Writes the fields, or <see langword="null"/> for none.</param>
	/// <returns>A <see cref="Task"/> that completes when the frame is written.</returns>
	/// <exception cref="IOException">Thrown when the channel is gone or the frame is too large.</exception>
	public Task SendAsync(SshUserFrame kind, uint program, Action<BinaryWriter>? fields = null)
	{
		using MemoryStream buffer = new();
		using (BinaryWriter writer = new(buffer, Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(0);
			writer.Write((byte)kind);
			writer.Write(program);
			fields?.Invoke(writer);
		}

		return WriteAsync(buffer.ToArray());
	}

	/// <summary>Sends a block of data.</summary>
	/// <param name="kind">The kind.</param>
	/// <param name="program">The program.</param>
	/// <param name="data">From one to <see cref="BLOCK"/> bytes.</param>
	/// <returns>A <see cref="Task"/> that completes when the frame is written.</returns>
	public Task SendDataAsync(SshUserFrame kind, uint program, ReadOnlySpan<byte> data)
	{
		byte[] message = new byte[HEAD + data.Length];
		message[sizeof(int)] = (byte)kind;
		BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(sizeof(int) + 1), program);
		data.CopyTo(message.AsSpan(HEAD));

		return WriteAsync(message);
	}

	/// <summary>Reads the next frame.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the frame, or <see langword="null"/> when the other side closed the
	/// channel.
	/// </returns>
	/// <exception cref="IOException">Thrown when the frame is cut short or too large.</exception>
	public async Task<(SshUserFrame Kind, uint Program, byte[] Fields)?> ReadAsync(CancellationToken cancellationToken)
	{
		byte[] head = new byte[HEAD];
		int read = await channel.ReadAtLeastAsync(head, HEAD, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			return null;
		}

		int length = BinaryPrimitives.ReadInt32LittleEndian(head);

		if (read < HEAD || length is < HEAD - sizeof(int) or > LARGEST)
		{
			throw Malformed();
		}

		byte[] fields = new byte[length - (HEAD - sizeof(int))];
		await channel.ReadExactlyAsync(fields, cancellationToken).ConfigureAwait(false);

		return ((SshUserFrame)head[sizeof(int)], BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(sizeof(int) + 1)), fields);
	}

	/// <summary>Reads the fields of a frame.</summary>
	/// <param name="fields">The bytes of the fields.</param>
	/// <param name="read">Reads them.</param>
	/// <returns>What <paramref name="read"/> gives.</returns>
	/// <exception cref="IOException">Thrown when the fields are not as written.</exception>
	public static T Parse<T>(byte[] fields, Func<BinaryReader, T> read)
	{
		using BinaryReader reader = new(new MemoryStream(fields, writable: false), Encoding.UTF8);

		try
		{
			T value = read(reader);

			return reader.BaseStream.Position == fields.Length ? value : throw Malformed();
		}
		catch (Exception exception) when (exception is ArgumentException or FormatException)
		{
			throw Malformed();
		}
	}

	/// <summary>Reads how many items follow, at most as many as the frame can hold.</summary>
	public static int Count(BinaryReader reader)
	{
		int count = reader.ReadInt32();

		return count >= 0 && count <= reader.BaseStream.Length - reader.BaseStream.Position ? count : throw Malformed();
	}

	public static void Write(BinaryWriter writer, IReadOnlyCollection<KeyValuePair<string, string>> variables)
	{
		writer.Write(variables.Count);

		foreach ((string name, string value) in variables)
		{
			writer.Write(name);
			writer.Write(value);
		}
	}

	public static Dictionary<string, string> ReadVariables(BinaryReader reader)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		for (int left = Count(reader); left > 0; left--)
		{
			string name = reader.ReadString();
			variables[name] = reader.ReadString();
		}

		return variables;
	}

	public static IOException Malformed() => new("A message to or from the process of an account is not as written.");

	/// <summary>Closes the channel, at which whoever reads it, here and there, ends what it does.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public ValueTask BreakAsync()
	{
		_broken = true;

		return channel.DisposeAsync();
	}

	public void Dispose() => _writing.Dispose();

	private static IOException Stopped() => new("The other side of the channel to the process of an account takes no more.");

	private async Task WriteAsync(byte[] message)
	{
		if (message.Length > LARGEST)
		{
			throw new IOException("A message to or from the process of an account is too large.");
		}

		BinaryPrimitives.WriteInt32LittleEndian(message, message.Length - sizeof(int));
		await _writing.WaitAsync().ConfigureAwait(false);

		try
		{
			if (_broken)
			{
				throw Stopped();
			}

			// Only this bound ends a write: half a frame ends the channel for every program.
			using CancellationTokenSource bound = new(writeTime ?? WriteTime);

			try
			{
				await channel.WriteAsync(message, bound.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				await BreakAsync().ConfigureAwait(false);

				throw Stopped();
			}
		}
		finally
		{
			_ = _writing.Release();
		}
	}
}

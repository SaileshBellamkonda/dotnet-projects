// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.IO.Pipelines;
using System.Text;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>Sends and reads the lines that come before the binary packet protocol.</summary>
/// <remarks>Specification: RFC 4253 sections 4.2 and 5.</remarks>
internal static class SshIdentificationExchange
{
	private const int LINE_END_LENGTH = 2;

	/// <summary>Sends lines, each ended by CR LF, in one write.</summary>
	public static async ValueTask SendAsync(PipeWriter output, IEnumerable<string> lines, CancellationToken cancellationToken)
	{
		foreach (string line in lines)
		{
			output.Advance(Encoding.UTF8.GetBytes(line, output.GetSpan(Encoding.UTF8.GetByteCount(line))));
			output.Write("\r\n"u8);
		}

		await output.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the peer's identification and leaves every byte after its LF in <paramref name="input"/>.
	/// </summary>
	/// <param name="input">The bytes from the peer.</param>
	/// <param name="limits">The caps on the lines a server sends before its identification.</param>
	/// <param name="earlierLine">
	/// Takes the lines a server sends before its identification, as text; <see langword="null"/> when the peer is a
	/// client, which sends none.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the identification line without its line end.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the peer sends something else or the input ends.</exception>
	public static async ValueTask<byte[]> ReceiveAsync(PipeReader input, SshLimits limits, Action<string>? earlierLine, CancellationToken cancellationToken)
	{
		int earlier = 0;
		long earlierBytes = 0;

		while (true)
		{
			byte[] line = await ReadLineAsync(input, limits, client: earlierLine is not null, cancellationToken).ConfigureAwait(false);

			if (line.AsSpan().StartsWith("SSH-"u8))
			{
				return line;
			}

			// Gap TRN-G1.
			if (earlierLine is null || earlier == limits.MaximumIdentificationLines)
			{
				throw Violation("The peer did not send its identification.");
			}

			earlier++;
			earlierBytes += line.Length;

			if (earlierBytes > limits.MaximumHandshakeMemory)
			{
				throw Violation("The peer sent too much before its identification.");
			}

			earlierLine(Encoding.UTF8.GetString(line));
		}
	}

	private static SshDisconnectedException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	/// <summary>
	/// Reads one line ended by CR LF, holding no more of it than its cap. A server's line of version 1.99 may end in
	/// LF alone.
	/// </summary>
	private static async ValueTask<byte[]> ReadLineAsync(PipeReader input, SshLimits limits, bool client, CancellationToken cancellationToken)
	{
		while (true)
		{
			ReadResult result = await input.ReadAsync(cancellationToken).ConfigureAwait(false);
			ReadOnlySequence<byte> buffer = result.Buffer;
			SequencePosition? end = buffer.PositionOf((byte)'\n');
			long length = end is null ? buffer.Length : buffer.Slice(0, end.Value).Length + 1;

			// Only a server sends other lines, which may be longer than an identification.
			// Gaps TRN-G1, TRN-G28.
			int cap = client && !StartsAsIdentification(buffer) ? limits.MaximumIdentificationLineLength : SshIdentification.MAXIMUM_LINE_LENGTH;

			if (end is null ? length >= cap : length > cap)
			{
				throw Violation("A line before the packet protocol is too long.");
			}

			if (end is null)
			{
				if (result.IsCompleted)
				{
					throw new SshDisconnectedException("The connection was lost before the identification.")
					{
						DisconnectReason = SshDisconnectReason.ConnectionLost,
					};
				}

				input.AdvanceTo(buffer.Start, buffer.End);

				continue;
			}

			byte[] line = buffer.Slice(0, length).ToArray();
			input.AdvanceTo(buffer.GetPosition(length));

			if (line.Length >= LINE_END_LENGTH && line[^LINE_END_LENGTH] == (byte)'\r')
			{
				return line[..^LINE_END_LENGTH];
			}

			// Gap TRN-G2: a server in compatibility mode sends no CR (RFC 4253 section 5.1).
			return client && line.AsSpan().StartsWith("SSH-1.99-"u8)
				? line[..^1]
				: throw Violation("A line before the packet protocol does not end in CR LF.");
		}
	}

	private static bool StartsAsIdentification(in ReadOnlySequence<byte> buffer)
	{
		SequenceReader<byte> reader = new(buffer);

		return reader.IsNext("SSH-"u8);
	}
}

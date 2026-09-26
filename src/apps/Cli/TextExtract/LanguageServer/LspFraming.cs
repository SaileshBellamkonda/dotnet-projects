// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

/// <summary>
/// What <see cref="LspFraming.Read"/> found next on the input.
/// </summary>
internal enum LspFrameKind
{
	/// <summary>
	/// A message whose content was read whole.
	/// </summary>
	Message = 0,

	/// <summary>
	/// A header block without a usable <c>Content-Length</c> header; the next read looks for the next one.
	/// </summary>
	Malformed = 1,

	/// <summary>
	/// A message longer than <see cref="LspFraming.MAX_CONTENT_BYTES"/>; its content was skipped.
	/// </summary>
	TooLarge = 2,

	/// <summary>
	/// The input ended, between two messages or inside one.
	/// </summary>
	End = 3,
}

/// <summary>
/// The base protocol of the language server protocol: each message is a header block, ended by an empty line, and as many bytes of
/// content as its <c>Content-Length</c> header says.
/// </summary>
/// <remarks>
/// <para>
/// Header names are compared ignoring case and every header but <c>Content-Length</c> is ignored. A line ends with a line feed, a
/// carriage return before it dropped. After a block that gives no length, the bytes that follow are read as header lines until a
/// <c>Content-Length</c> header is found, also one that the unread content left on the same line.
/// </para>
/// <para>
/// A read of standard input cannot be interrupted, so each read runs beside the caller and the wait for it observes the token. A
/// cancelled read is left behind: it is never completed with <see cref="Stream.EndRead(IAsyncResult)"/> and may still write into the
/// buffer of the instance, so the instance must not be used again after a cancellation. This is valid only because a cancelled
/// language server ends the process.
/// </para>
/// </remarks>
internal sealed class LspFraming
{
	/// <summary>
	/// The largest content of a message, in bytes: room for a template at the size limit of the engine with every character
	/// escaped, several times over.
	/// </summary>
	internal const int MAX_CONTENT_BYTES = 8 * 1024 * 1024;

	private const int BUFFER_BYTES = 4096;
	private const int HEADER_LINE_BYTES = 1024;
	private const string LENGTH_HEADER = "Content-Length:";

	private readonly Stream _input;
	private readonly byte[] _buffer = new byte[BUFFER_BYTES];
	private readonly byte[] _line = new byte[HEADER_LINE_BYTES];
	private int _position;
	private int _count;

	/// <summary>
	/// Initializes the framing of one input.
	/// </summary>
	/// <param name="input">The stream the messages are read from; the caller owns it.</param>
	internal LspFraming(Stream input)
	{
		ArgumentNullException.ThrowIfNull(input);

		_input = input;
	}

	/// <summary>
	/// Writes one message with its header and flushes the stream.
	/// </summary>
	/// <param name="output">The stream that receives the message.</param>
	/// <param name="content">The content of the message, UTF-8.</param>
	internal static void Write(Stream output, byte[] content)
	{
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(content);

		byte[] header = Encoding.ASCII.GetBytes(LENGTH_HEADER + " " + content.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");

		// One write for both, so that no reader of the other end sees a header without its content for long.
		byte[] message = [.. header, .. content];
		output.Write(message);
		output.Flush();
	}

	/// <summary>
	/// Reads the next message.
	/// </summary>
	/// <param name="content">The content of the message for <see cref="LspFrameKind.Message"/>; otherwise empty.</param>
	/// <param name="cancellationToken">The token that cancels the read, also while no byte arrives.</param>
	/// <returns>What was found.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <exception cref="IOException">Thrown when the input fails.</exception>
	internal LspFrameKind Read(out byte[] content, CancellationToken cancellationToken)
	{
		content = [];
		long? length = null;
		bool headers = false;
		while (true)
		{
			if (!TryReadLine(out string line, cancellationToken))
			{
				return LspFrameKind.End;
			}

			if (line.Length > 0)
			{
				headers = true;
				length = ReadLength(line) ?? length;
			}
			else if (headers)
			{
				break;
			}
		}

		if (length is not { } expected)
		{
			return LspFrameKind.Malformed;
		}

		if (expected > MAX_CONTENT_BYTES)
		{
			Skip(expected, cancellationToken);
			return LspFrameKind.TooLarge;
		}

		byte[] bytes = new byte[expected];
		if (!TryReadExactly(bytes, cancellationToken))
		{
			return LspFrameKind.End;
		}

		content = bytes;
		return LspFrameKind.Message;
	}

	// The header is looked for anywhere on the line that is not inside a longer header name: the unread content of a block without a
	// length ends up in front of the next header. A value that is not a number leaves the block without a length.
	private static long? ReadLength(string line)
	{
		int at = line.LastIndexOf(LENGTH_HEADER, StringComparison.OrdinalIgnoreCase);
		if (at < 0 || (at > 0 && (char.IsAsciiLetterOrDigit(line[at - 1]) || line[at - 1] == '-')))
		{
			return null;
		}

		return long.TryParse(line.AsSpan(at + LENGTH_HEADER.Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long length) ? length : null;
	}

	private bool TryReadLine(out string line, CancellationToken cancellationToken)
	{
		line = string.Empty;
		int length = 0;
		while (true)
		{
			if (_position == _count && !TryFill(cancellationToken))
			{
				return false;
			}

			byte value = _buffer[_position++];
			if (value == (byte)'\n')
			{
				break;
			}

			if (length == _line.Length)
			{
				// Only the end of a very long line can be a header.
				length /= 2;
				Array.Copy(_line, _line.Length - length, _line, 0, length);
			}

			_line[length++] = value;
		}

		if (length > 0 && _line[length - 1] == (byte)'\r')
		{
			length--;
		}

		line = Encoding.Latin1.GetString(_line, 0, length);
		return true;
	}

	private bool TryReadExactly(byte[] target, CancellationToken cancellationToken)
	{
		int done = 0;
		while (done < target.Length)
		{
			if (_position == _count && !TryFill(cancellationToken))
			{
				return false;
			}

			int take = Math.Min(_count - _position, target.Length - done);
			Array.Copy(_buffer, _position, target, done, take);
			_position += take;
			done += take;
		}

		return true;
	}

	private void Skip(long length, CancellationToken cancellationToken)
	{
		while (length > 0 && (_position < _count || TryFill(cancellationToken)))
		{
			int take = (int)Math.Min(_count - _position, length);
			_position += take;
			length -= take;
		}
	}

	private bool TryFill(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		// On cancellation this read is abandoned without EndRead; see the remarks of the class for why that is acceptable here.
		IAsyncResult pending = _input.BeginRead(_buffer, 0, _buffer.Length, callback: null, state: null);
		_ = WaitHandle.WaitAny([pending.AsyncWaitHandle, cancellationToken.WaitHandle]);
		cancellationToken.ThrowIfCancellationRequested();

		_position = 0;
		_count = _input.EndRead(pending);
		return _count > 0;
	}
}

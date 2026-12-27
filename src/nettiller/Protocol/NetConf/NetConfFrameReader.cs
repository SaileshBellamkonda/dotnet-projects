// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Reads the messages of a NETCONF stream, however the bytes arrive, and holds no more than one message of the limit and one read.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6242 sections 4.2 (chunked framing) and 4.3 (end-of-message framing).</para>
/// <para>
/// In end-of-message framing the white space before a document is left out, as a peer may end the line after a marker; in chunked framing nothing may stand between messages, as the grammar has no room for it. A message
/// is delivered only when it is complete. After a failure the position in the stream is unknown, so the reader is not used again.
/// </para>
/// </remarks>
/// <param name="stream">The stream of the session; the reader does not dispose it.</param>
/// <param name="maxMessageBytes">The most bytes of one message, its framing not counted.</param>
internal sealed class NetConfFrameReader(Stream stream, int maxMessageBytes)
{
	private const int BUFFER_LENGTH = 8192;

	private const byte LINE_FEED = (byte)'\n';

	private const byte HASH = (byte)'#';

	// How far to fall back in the marker after a byte that does not continue it (the table of Knuth, Morris and Pratt).
	private static readonly int[] _fallback = [0, 1, 0, 1, 2, 3];

	private readonly byte[] _buffer = new byte[BUFFER_LENGTH];

	private int _start;

	private int _end;

	/// <summary>Gets the marker that ends a message in end-of-message framing.</summary>
	internal static ReadOnlySpan<byte> EndMarker => "]]>]]>"u8;

	/// <summary>Gets or sets the framing of the messages that are read from here on, those already received included.</summary>
	internal NetConfFraming Framing { get; set; }

	/// <summary>Gets a value indicating whether bytes other than white space have arrived that no message delivered yet holds.</summary>
	internal bool HasBufferedContent => _buffer.AsSpan(_start, _end - _start).ContainsAnyExcept(" \t\r\n"u8);

	/// <summary>Reads the next message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message, or <see langword="null"/> when the stream ended between messages.</returns>
	/// <exception cref="DeviceProtocolException">The framing is broken.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The message is longer than the limit.</exception>
	/// <exception cref="DeviceConnectionException">The stream failed, or ended inside a message.</exception>
	internal ValueTask<byte[]?> ReadMessageAsync(CancellationToken cancellationToken = default) =>
		Framing == NetConfFraming.Chunked ? ReadChunkedAsync(cancellationToken) : ReadEndOfMessageAsync(cancellationToken);

	private static DeviceProtocolException Broken() => new("The NETCONF peer broke the framing of RFC 6242.");

	private static DeviceConnectionException Lost() => new("The NETCONF stream ended or failed inside a message.");

	private DeviceOutputLimitExceededException TooLong() => new(string.Create(CultureInfo.InvariantCulture, $"A NETCONF message is longer than the limit of {maxMessageBytes} bytes."));

	private async ValueTask<byte[]?> ReadEndOfMessageAsync(CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> message = new();
		int matched = 0;
		while (true)
		{
			if (!await FillAsync(cancellationToken).ConfigureAwait(false))
			{
				return message.WrittenSpan.ContainsAnyExcept(" \t\r\n"u8) ? throw Lost() : null;
			}

			while (_start < _end)
			{
				if (matched == 0)
				{
					ReadOnlySpan<byte> rest = _buffer.AsSpan(_start, _end - _start);
					int bracket = rest.IndexOf((byte)']');
					int plain = bracket < 0 ? rest.Length : bracket;
					message.Write(rest[..plain]);
					_start += plain;
				}

				if (_start < _end)
				{
					byte next = _buffer[_start++];
					while (matched > 0 && next != EndMarker[matched])
					{
						matched = _fallback[matched - 1];
					}

					matched += next == EndMarker[matched] ? 1 : 0;
					message.Write([next]);
				}

				if (matched == EndMarker.Length)
				{
					return message.WrittenSpan[..^matched].TrimStart(" \t\r\n"u8).ToArray();
				}

				if (message.WrittenCount - matched > maxMessageBytes)
				{
					throw TooLong();
				}
			}
		}
	}

	private async ValueTask<byte[]?> ReadChunkedAsync(CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> message = new();
		int next = await NextAsync(cancellationToken).ConfigureAwait(false);
		if (next < 0)
		{
			return null;
		}

		while (true)
		{
			Expect(next, LINE_FEED);
			Expect(await NextAsync(cancellationToken).ConfigureAwait(false), HASH);
			next = await NextAsync(cancellationToken).ConfigureAwait(false);
			if (next == HASH)
			{
				Expect(await NextAsync(cancellationToken).ConfigureAwait(false), LINE_FEED);
				return message.WrittenCount > 0 ? message.WrittenSpan.ToArray() : throw Broken();
			}

			int size = await ReadSizeAsync(next, maxMessageBytes - message.WrittenCount, cancellationToken).ConfigureAwait(false);
			while (size > 0)
			{
				if (!await FillAsync(cancellationToken).ConfigureAwait(false))
				{
					throw Lost();
				}

				int part = Math.Min(size, _end - _start);
				message.Write(_buffer.AsSpan(_start, part));
				_start += part;
				size -= part;
			}

			next = await NextAsync(cancellationToken).ConfigureAwait(false);
			if (next < 0)
			{
				throw Lost();
			}
		}
	}

	// The size of a chunk: 1 to 4294967295 without a leading zero, then a line feed. A size that the message has no room for is refused before any of its data is read.
	private async ValueTask<int> ReadSizeAsync(int first, int room, CancellationToken cancellationToken)
	{
		if (first is < '1' or > '9')
		{
			throw first < 0 ? Lost() : Broken();
		}

		long size = first - '0';
		while (true)
		{
			int next = await NextAsync(cancellationToken).ConfigureAwait(false);
			if (next == LINE_FEED)
			{
				return size > room ? throw TooLong() : (int)size;
			}

			if (next is < '0' or > '9')
			{
				throw next < 0 ? Lost() : Broken();
			}

			size = (size * 10) + (next - '0');
			if (size > uint.MaxValue)
			{
				throw Broken();
			}
		}
	}

	private static void Expect(int actual, byte expected)
	{
		if (actual != expected)
		{
			throw actual < 0 ? Lost() : Broken();
		}
	}

	private async ValueTask<int> NextAsync(CancellationToken cancellationToken) =>
		await FillAsync(cancellationToken).ConfigureAwait(false) ? _buffer[_start++] : -1;

	// Makes sure that a byte is buffered; false at the end of the stream.
	private async ValueTask<bool> FillAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_start < _end)
		{
			return true;
		}

		try
		{
			_end = await stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException)
		{
			throw Lost();
		}

		_start = 0;
		return _end > 0;
	}
}

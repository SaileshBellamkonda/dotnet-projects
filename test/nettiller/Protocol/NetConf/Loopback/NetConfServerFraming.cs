// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>The framing of the server (RFC 6242 sections 4.2 and 4.3), one byte at a time: plain rather than fast.</summary>
/// <param name="stream">The stream of the server end.</param>
internal sealed class NetConfServerFraming(Stream stream)
{
	private readonly byte[] _buffer = new byte[4096];

	private int _next;

	private int _filled;

	public bool Chunked { get; set; }

	public static byte[] Encode(string message, bool chunked)
	{
		int length = Encoding.UTF8.GetByteCount(message);
		return Encoding.UTF8.GetBytes(chunked ? string.Create(CultureInfo.InvariantCulture, $"\n#{length}\n{message}\n##\n") : message + "]]>]]>");
	}

	/// <summary>Reads a message; <see langword="null"/> at the end of the stream or when the framing is broken, which both end a session.</summary>
	public async Task<string?> ReadAsync(CancellationToken cancellationToken)
	{
		List<byte> message = [];
		if (!Chunked)
		{
			while (!EndsWithMarker(message))
			{
				int next = await ByteAsync(cancellationToken).ConfigureAwait(false);
				if (next < 0)
				{
					return null;
				}

				message.Add((byte)next);
			}

			return Encoding.UTF8.GetString([.. message], 0, message.Count - 6).Trim();
		}

		while (true)
		{
			if (await ByteAsync(cancellationToken).ConfigureAwait(false) != '\n' || await ByteAsync(cancellationToken).ConfigureAwait(false) != '#')
			{
				return null;
			}

			StringBuilder header = new();
			int next;
			while ((next = await ByteAsync(cancellationToken).ConfigureAwait(false)) != '\n')
			{
				if (next < 0 || header.Length > 10)
				{
					return null;
				}

				_ = header.Append((char)next);
			}

			string text = header.ToString();
			if (text == "#")
			{
				return message.Count == 0 ? null : Encoding.UTF8.GetString([.. message]);
			}

			if (text.Length == 0 || text[0] == '0' || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int size))
			{
				return null;
			}

			for (; size > 0; size--)
			{
				next = await ByteAsync(cancellationToken).ConfigureAwait(false);
				if (next < 0)
				{
					return null;
				}

				message.Add((byte)next);
			}
		}
	}

	private static bool EndsWithMarker(List<byte> message) =>
		message.Count >= 6 && message[^1] == '>' && message[^2] == ']' && message[^3] == ']' && message[^4] == '>' && message[^5] == ']' && message[^6] == ']';

	private async Task<int> ByteAsync(CancellationToken cancellationToken)
	{
		if (_next == _filled)
		{
			_filled = await stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
			_next = 0;
			if (_filled == 0)
			{
				return -1;
			}
		}

		return _buffer[_next++];
	}
}

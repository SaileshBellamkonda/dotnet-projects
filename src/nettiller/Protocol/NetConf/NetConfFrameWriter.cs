// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Writes one NETCONF message to a stream in the framing of the session.</summary>
/// <remarks>Specification: RFC 6242 sections 4.2 and 4.3. A message is one chunk.</remarks>
internal static class NetConfFrameWriter
{
	/// <summary>Writes a message as one write.</summary>
	/// <param name="stream">The stream of the session.</param>
	/// <param name="message">The message; at least one byte.</param>
	/// <param name="framing">The framing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that ends when the message is written and flushed.</returns>
	/// <exception cref="ArgumentException">The message is empty.</exception>
	/// <exception cref="DeviceUnsupportedException">The framing is end-of-message and the message would end early in it.</exception>
	internal static async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> message, NetConfFraming framing, CancellationToken cancellationToken = default)
	{
		if (message.IsEmpty)
		{
			throw new ArgumentException("A NETCONF message holds at least one byte.", nameof(message));
		}

		ArrayBufferWriter<byte> frame = new(message.Length + 32);
		if (framing == NetConfFraming.Chunked)
		{
			frame.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\n#{message.Length}\n")));
			frame.Write(message.Span);
			frame.Write("\n##\n"u8);
		}
		else
		{
			frame.Write(message.Span);
			frame.Write(NetConfFrameReader.EndMarker);

			// The marker must not appear in the message, nor be completed by the end of the message and the start of the marker.
			if (frame.WrittenSpan.IndexOf(NetConfFrameReader.EndMarker) != message.Length)
			{
				throw new DeviceUnsupportedException("The NETCONF message holds the end marker of RFC 6242 section 4.3, which the end-of-message framing cannot carry.");
			}
		}

		await stream.WriteAsync(frame.WrittenMemory, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}
}

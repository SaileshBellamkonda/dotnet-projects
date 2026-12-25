// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Reads recordings and verifies their chain.
/// </summary>
/// <remarks>
/// <para>
/// A frame is returned only after its hash is verified. No buffer is made for a length before the length is checked
/// against what the stream holds and the largest frame the recorder writes.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
public static partial class SshRecordingReader
{
	/// <summary>Reads and verifies the header of a part.</summary>
	/// <param name="part">The part, positioned at its start.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the header.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="part"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshRecordingException">Thrown when the header cannot be verified or the version is unknown.</exception>
	public static async ValueTask<SshRecordingHeader> ReadHeaderAsync(Stream part, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(part);

		return (await ReadPartHeaderAsync(part, 1, cancellationToken).ConfigureAwait(false)).Header;
	}

	/// <summary>Reads the frames of a recording, part after part.</summary>
	/// <param name="parts">The parts in order, each positioned at its start.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>An <see cref="IAsyncEnumerable{T}"/> of the frames before the end frame, in order.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="parts"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="parts"/> is empty.</exception>
	/// <exception cref="SshRecordingException">
	/// Thrown while enumerating, after the frames before it have been returned, at the first position that cannot be
	/// verified, or at the end of a recording without its end frame. An unknown version is refused before any frame.
	/// </exception>
	public static IAsyncEnumerable<SshRecordingFrame> ReadAsync(IReadOnlyList<Stream> parts, CancellationToken cancellationToken = default)
	{
		Check(parts);

		return FramesAsync(parts, new Tip(), cancellationToken);
	}

	/// <summary>Reads a whole recording and says what it amounts to.</summary>
	/// <param name="parts">The parts in order, each positioned at its start.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the summary of a complete recording.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="parts"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="parts"/> is empty.</exception>
	/// <exception cref="SshRecordingException">Thrown where reading the recording fails.</exception>
	public static async ValueTask<SshRecordingSummary> VerifyAsync(IReadOnlyList<Stream> parts, CancellationToken cancellationToken = default)
	{
		Check(parts);
		Tip tip = new();

		await foreach (SshRecordingFrame _ in FramesAsync(parts, tip, cancellationToken).ConfigureAwait(false))
		{
		}

		return new SshRecordingSummary { RecordingId = tip.RecordingId, Frames = tip.Frames, Hash = tip.Hash };
	}

	/// <summary>
	/// Gets when the last frame of a part was written, or its start; <see langword="null"/> when its header cannot be
	/// read. Nothing but the header is verified.
	/// </summary>
	internal static async ValueTask<DateTimeOffset?> LastWrittenAsync(Stream part, CancellationToken cancellationToken)
	{
		PartHeader header;

		try
		{
			header = await ReadPartHeaderAsync(part, 1, cancellationToken).ConfigureAwait(false);
		}
		catch (SshRecordingException)
		{
			return null;
		}

		DateTimeOffset last = header.Header.Started;
		byte[] start = new byte[sizeof(uint) + SshRecordingFormat.BODY_PREFIX_LENGTH];
		byte[] passed = new byte[8192];

		while (await FillAsync(part, start, cancellationToken).ConfigureAwait(false) == start.Length)
		{
			uint length = BinaryPrimitives.ReadUInt32BigEndian(start);

			if (length is < SshRecordingFormat.BODY_PREFIX_LENGTH or > SshRecordingFormat.BODY_PREFIX_LENGTH + SshRecordingFormat.MAXIMUM_PAYLOAD)
			{
				break;
			}

			TimeSpan offset = Offset(start.AsSpan(sizeof(uint) + sizeof(byte)));

			// A time past the last date: the frame is damaged.
			if (offset > DateTimeOffset.MaxValue - header.Header.Started)
			{
				break;
			}

			last = header.Header.Started + offset;
			int rest = (int)length - SshRecordingFormat.BODY_PREFIX_LENGTH + SshRecordingFormat.HASH_LENGTH;

			while (rest > 0)
			{
				int read = await part.ReadAsync(passed.AsMemory(0, Math.Min(rest, passed.Length)), cancellationToken).ConfigureAwait(false);

				if (read == 0)
				{
					return last;
				}

				rest -= read;
			}
		}

		return last;
	}

	private static void Check(IReadOnlyList<Stream> parts)
	{
		ArgumentNullException.ThrowIfNull(parts);
		ArgumentOutOfRangeException.ThrowIfZero(parts.Count, nameof(parts));
	}

	private static async IAsyncEnumerable<SshRecordingFrame> FramesAsync(
		IReadOnlyList<Stream> parts,
		Tip tip,
		[EnumeratorCancellation] CancellationToken cancellationToken)
	{
		long end = 0;

		for (int index = 0; index < parts.Count; index++)
		{
			Stream part = parts[index];
			int number = index + 1;
			PartHeader header = await ReadPartHeaderAsync(part, number, cancellationToken).ConfigureAwait(false);

			// The part that follows the one before: its number, its recording and the hash it goes on from.
			if (header.Header.Part != number
				|| !header.Previous.AsSpan().SequenceEqual(tip.Hash)
				|| (index > 0 && header.Header.RecordingId != tip.RecordingId))
			{
				throw Broken(SshRecordingFault.BrokenChain, "The part does not follow the one before it.", number, 0);
			}

			tip.RecordingId = header.Header.RecordingId;
			byte[] previous = header.Hash;
			end = header.Length;

			while (await ReadFrameAsync(part, previous, number, end, cancellationToken).ConfigureAwait(false) is { } frame)
			{
				previous = frame.AsSpan(frame.Length - SshRecordingFormat.HASH_LENGTH).ToArray();
				(SshRecordingFrameKind kind, ulong? count, SshRecordingFrame? read) = Parse(frame, number, end);

				if (kind == SshRecordingFrameKind.End)
				{
					if (count != (ulong)tip.Frames)
					{
						throw Broken(SshRecordingFault.BrokenChain, "Frames are missing before the end frame.", number, end);
					}

					tip.Hash = previous;
					await NothingFollowsAsync(parts, index, end + frame.Length, cancellationToken).ConfigureAwait(false);

					yield break;
				}

				tip.Frames++;
				tip.Hash = previous;
				end += frame.Length;

				yield return read!;
			}

			// A part without a frame hands on the hash of its header.
			tip.Hash = previous;
		}

		throw Broken(SshRecordingFault.Truncated, "The recording stops before its end frame.", parts.Count, end);
	}

	// Returns the next frame with its hash verified, or null at the end of the part.
	private static async ValueTask<byte[]?> ReadFrameAsync(Stream part, byte[] previous, int number, long position, CancellationToken cancellationToken)
	{
		byte[] prefix = new byte[sizeof(uint)];
		int read = await FillAsync(part, prefix, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			return null;
		}

		if (read < prefix.Length)
		{
			throw Broken(SshRecordingFault.Truncated, "The recording is cut off in a frame.", number, position);
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(prefix);

		if (length is < SshRecordingFormat.BODY_PREFIX_LENGTH or > SshRecordingFormat.BODY_PREFIX_LENGTH + SshRecordingFormat.MAXIMUM_PAYLOAD)
		{
			throw Broken(SshRecordingFault.BadLength, "A frame has a length that no frame has.", number, position);
		}

		int rest = (int)length + SshRecordingFormat.HASH_LENGTH;

		if (part.CanSeek && part.Length - part.Position < rest)
		{
			throw Broken(SshRecordingFault.Truncated, "The recording is cut off in a frame.", number, position);
		}

		byte[] frame = new byte[sizeof(uint) + rest];
		prefix.CopyTo(frame, 0);

		if (await FillAsync(part, frame.AsMemory(sizeof(uint)), cancellationToken).ConfigureAwait(false) < rest)
		{
			throw Broken(SshRecordingFault.Truncated, "The recording is cut off in a frame.", number, position);
		}

		byte[] hash = new byte[SshRecordingFormat.HASH_LENGTH];
		SshRecordingEncoding.Chain(previous, frame.AsSpan(0, frame.Length - hash.Length), hash);

		return frame.AsSpan(frame.Length - hash.Length).SequenceEqual(hash)
			? frame
			: throw Broken(SshRecordingFault.BrokenChain, "A frame does not fit the chain.", number, position);
	}

	// A kind or a payload that the recorder does not write, under a hash that fits.
	private static (SshRecordingFrameKind Kind, ulong? Count, SshRecordingFrame? Frame) Parse(byte[] frame, int number, long position)
	{
		SshRecordingFrameKind kind = (SshRecordingFrameKind)frame[sizeof(uint)];
		TimeSpan offset = Offset(frame.AsSpan(sizeof(uint) + sizeof(byte)));
		int start = sizeof(uint) + SshRecordingFormat.BODY_PREFIX_LENGTH;
		ReadOnlyMemory<byte> payload = frame.AsMemory(start, frame.Length - start - SshRecordingFormat.HASH_LENGTH);
		ReadOnlySpan<byte> bytes = payload.Span;

		return kind switch
		{
			SshRecordingFrameKind.Output or SshRecordingFrameKind.Input =>
				(kind, null, new SshRecordingFrame { Kind = kind, Offset = offset, Data = payload }),
			SshRecordingFrameKind.Resize when bytes.Length == 2 * sizeof(uint) =>
				(kind, null, new SshRecordingFrame
				{
					Kind = kind,
					Offset = offset,
					Columns = BinaryPrimitives.ReadUInt32BigEndian(bytes),
					Rows = BinaryPrimitives.ReadUInt32BigEndian(bytes[sizeof(uint)..]),
				}),
			SshRecordingFrameKind.ExitStatus when bytes.Length == sizeof(uint) =>
				(kind, null, new SshRecordingFrame { Kind = kind, Offset = offset, ExitStatus = BinaryPrimitives.ReadUInt32BigEndian(bytes) }),
			SshRecordingFrameKind.ExitSignal when bytes.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32BigEndian(bytes) == bytes.Length - sizeof(uint) =>
				(kind, null, new SshRecordingFrame { Kind = kind, Offset = offset, SignalName = Encoding.UTF8.GetString(bytes[sizeof(uint)..]) }),
			SshRecordingFrameKind.End when bytes.Length == sizeof(ulong) => (kind, BinaryPrimitives.ReadUInt64BigEndian(bytes), null),
			_ => throw Broken(SshRecordingFault.NotARecording, "A frame holds what no recording holds.", number, position),
		};
	}

	private static async ValueTask NothingFollowsAsync(IReadOnlyList<Stream> parts, int index, long position, CancellationToken cancellationToken)
	{
		if (await FillAsync(parts[index], new byte[1], cancellationToken).ConfigureAwait(false) > 0)
		{
			throw Broken(SshRecordingFault.BrokenChain, "Data follows the end frame.", index + 1, position);
		}

		if (index < parts.Count - 1)
		{
			throw Broken(SshRecordingFault.BrokenChain, "A part follows the end frame.", index + 2, 0);
		}
	}

	private static TimeSpan Offset(ReadOnlySpan<byte> bytes) =>
		TimeSpan.FromTicks((long)Math.Min(BinaryPrimitives.ReadUInt64BigEndian(bytes), (ulong)(TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMicrosecond)) * TimeSpan.TicksPerMicrosecond);

	private static ValueTask<int> FillAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken) =>
		stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);

	private static SshRecordingException Broken(SshRecordingFault fault, string message, int part, long position) =>
		new($"{message} Part {part}, position {position}.") { Fault = fault, Part = part, Position = position };

	// How far a reading has come.
	private sealed class Tip
	{
		public string RecordingId { get; set; } = string.Empty;

		public long Frames { get; set; }

		public byte[] Hash { get; set; } = [];
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Recording;

// The header of a part.
// Specification: RFC 4251 section 5.
public static partial class SshRecordingReader
{
	private static async ValueTask<PartHeader> ReadPartHeaderAsync(Stream part, int number, CancellationToken cancellationToken)
	{
		byte[] prefix = new byte[SshRecordingFormat.HEADER_PREFIX_LENGTH];
		int read = await FillAsync(part, prefix, cancellationToken).ConfigureAwait(false);
		int magic = SshRecordingFormat.MAGIC.Length;

		if (read < magic || Encoding.ASCII.GetString(prefix, 0, magic) != SshRecordingFormat.MAGIC)
		{
			throw Broken(SshRecordingFault.NotARecording, "The file is not a recording.", number, 0);
		}

		// Before anything whose layout another version could change.
		if (read >= magic + sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(prefix.AsSpan(magic)) != SshRecordingFormat.VERSION)
		{
			throw Broken(SshRecordingFault.UnknownVersion, "The recording is of a version that is not read.", number, 0);
		}

		if (read < prefix.Length)
		{
			throw Broken(SshRecordingFault.Truncated, "The recording is cut off in its header.", number, 0);
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(prefix.AsSpan(magic + sizeof(ushort)));

		if (length > SshRecordingFormat.MAXIMUM_METADATA)
		{
			throw Broken(SshRecordingFault.BadLength, "The header has a length that no header has.", number, 0);
		}

		int rest = (int)length + SshRecordingFormat.HASH_LENGTH;

		if (part.CanSeek && part.Length - part.Position < rest)
		{
			throw Broken(SshRecordingFault.Truncated, "The recording is cut off in its header.", number, 0);
		}

		byte[] header = new byte[prefix.Length + rest];
		prefix.CopyTo(header, 0);

		if (await FillAsync(part, header.AsMemory(prefix.Length), cancellationToken).ConfigureAwait(false) < rest)
		{
			throw Broken(SshRecordingFault.Truncated, "The recording is cut off in its header.", number, 0);
		}

		byte[] hash = header[^SshRecordingFormat.HASH_LENGTH..];

		return SHA256.HashData(header.AsSpan(0, header.Length - hash.Length)).AsSpan().SequenceEqual(hash)
			? ParseHeader(header.AsSpan(prefix.Length, (int)length), hash, header.Length, number)
			: throw Broken(SshRecordingFault.BrokenChain, "The header does not fit its hash.", number, 0);
	}

	private static PartHeader ParseHeader(ReadOnlySpan<byte> metadata, byte[] hash, int length, int number)
	{
		try
		{
			SshDataReader reader = new(metadata);
			string recordingId = reader.ReadText();
			string connectionId = reader.ReadText();
			string? user = Present(reader.ReadText());
			string? address = Present(reader.ReadText());
			string? command = Present(reader.ReadText());
			string? terminal = Present(reader.ReadText());
			uint columns = reader.ReadUInt32();
			uint rows = reader.ReadUInt32();
			ulong started = reader.ReadUInt64();
			uint part = reader.ReadUInt32();
			byte[] previous = reader.ReadString().ToArray();
			ulong latest = (ulong)((DateTimeOffset.MaxValue - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond);

			if (reader.Remaining != 0 || started > latest || part > int.MaxValue)
			{
				throw Broken(SshRecordingFault.NotARecording, "The header holds what no recording holds.", number, 0);
			}

			SshRecordingHeader parsed = new()
			{
				Version = SshRecordingFormat.VERSION,
				RecordingId = recordingId,
				RemoteAddress = address,
				Started = DateTimeOffset.UnixEpoch.AddTicks((long)started * TimeSpan.TicksPerMicrosecond),
				Part = (int)part,
				Session = new SshRecordingContext
				{
					ConnectionId = connectionId,
					UserName = user,
					RemoteEndPoint = IPEndPoint.TryParse(address ?? string.Empty, out IPEndPoint? endPoint) ? endPoint : null,
					Command = command,
					TerminalType = terminal,
					Columns = columns,
					Rows = rows,
				},
			};

			return new PartHeader(parsed, hash, previous, length);
		}
		catch (SshException exception) when (exception is not SshRecordingException)
		{
			throw new SshRecordingException($"The header holds what no recording holds. Part {number}.", exception)
			{
				Fault = SshRecordingFault.NotARecording,
				Part = number,
			};
		}
	}

	private static string? Present(string value) => value.Length == 0 ? null : value;

	private readonly record struct PartHeader(SshRecordingHeader Header, byte[] Hash, byte[] Previous, int Length);
}

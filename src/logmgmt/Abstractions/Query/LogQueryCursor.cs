// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Query;

/// <summary>The position of a search: the last entry already seen, bound to the filter that found it.</summary>
/// <param name="Timestamp">The timestamp of that entry.</param>
/// <param name="Id">The id of that entry.</param>
/// <remarks>
/// The encoded form is opaque. It is not signed: the filters of a query apply whatever position it carries, so an altered
/// cursor moves the position and gives no access.
/// </remarks>
public sealed record LogQueryCursor(DateTimeOffset Timestamp, Guid Id)
{
	// Format byte, ticks, id and the hash of the filter.
	private const byte FORMAT = 1;
	private const int TICKS_OFFSET = 1;
	private const int ID_OFFSET = TICKS_OFFSET + sizeof(long);
	private const int HASH_OFFSET = ID_OFFSET + 16;
	private const int LENGTH = HASH_OFFSET + SHA256.HashSizeInBytes;

	/// <summary>Encodes a position of a query.</summary>
	/// <param name="query">The query whose filter the cursor is bound to; its page size and cursor are not part of it.</param>
	/// <param name="timestamp">The timestamp of the last entry seen.</param>
	/// <param name="id">The id of the last entry seen.</param>
	/// <returns>The cursor to put into <see cref="LogQuery.Cursor"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> is <see langword="null"/>.</exception>
	public static string Encode(LogQuery query, DateTimeOffset timestamp, Guid id)
	{
		ArgumentNullException.ThrowIfNull(query);

		Span<byte> bytes = stackalloc byte[LENGTH];
		bytes[0] = FORMAT;
		BinaryPrimitives.WriteInt64BigEndian(bytes[TICKS_OFFSET..], timestamp.UtcTicks);
		_ = id.TryWriteBytes(bytes[ID_OFFSET..]);
		HashFilter(query, bytes[HASH_OFFSET..]);

		return Base64Url.EncodeToString(bytes);
	}

	/// <summary>Reads a cursor of a query.</summary>
	/// <param name="query">The query that carries the cursor's filter.</param>
	/// <param name="cursor">A value that <see cref="Encode"/> returned.</param>
	/// <returns>The position the cursor holds.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> or <paramref name="cursor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="cursor"/> cannot be read or belongs to another filter.</exception>
	public static LogQueryCursor Decode(LogQuery query, string cursor)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(cursor);

		Span<byte> bytes = stackalloc byte[LENGTH];
		if (cursor.Length != Base64Url.GetEncodedLength(LENGTH)
			|| !Base64Url.IsValid(cursor, out int length) || length != LENGTH
			|| Base64Url.DecodeFromChars(cursor, bytes) != LENGTH
			|| bytes[0] != FORMAT)
		{
			throw new ArgumentException("The cursor cannot be read.", nameof(cursor));
		}

		long ticks = BinaryPrimitives.ReadInt64BigEndian(bytes[TICKS_OFFSET..]);
		if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
		{
			throw new ArgumentException("The cursor cannot be read.", nameof(cursor));
		}

		Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
		HashFilter(query, hash);

		return hash.SequenceEqual(bytes[HASH_OFFSET..])
			? new LogQueryCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new Guid(bytes[ID_OFFSET..HASH_OFFSET]))
			: throw new ArgumentException("The cursor belongs to another filter.", nameof(cursor));
	}

	// Every member of the query that decides which entries match. Lengths and presence marks keep the values apart.
	private static void HashFilter(LogQuery query, Span<byte> destination)
	{
		using MemoryStream stream = new();
		using (BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(query.From?.UtcTicks ?? -1);
			writer.Write(query.To?.UtcTicks ?? -1);

			writer.Write(query.ApplicationIds is null ? -1 : query.ApplicationIds.Count);
			foreach (Guid applicationId in (query.ApplicationIds ?? []).Order())
			{
				writer.Write(applicationId.ToByteArray());
			}

			WriteText(writer, query.MinimumLevel);
			WriteText(writer, query.TraceId);
			WriteText(writer, query.SpanId);
			WriteText(writer, string.IsNullOrWhiteSpace(query.Text) ? null : query.Text);
			writer.Write(query.SearchExceptionText);
			writer.Write(query.HasException is bool hasException ? (hasException ? 1 : 0) : -1);

			writer.Write(query.Properties.Count);
			foreach (KeyValuePair<string, string> property in query.Properties.OrderBy(static property => property.Key, StringComparer.Ordinal))
			{
				WriteText(writer, property.Key);
				WriteText(writer, property.Value);
			}
		}

		_ = SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length), destination);
	}

	private static void WriteText(BinaryWriter writer, string? value)
	{
		writer.Write(value is not null);
		if (value is not null)
		{
			writer.Write(value);
		}
	}
}

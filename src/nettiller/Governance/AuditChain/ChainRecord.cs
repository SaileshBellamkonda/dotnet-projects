// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// One record of the hash-chained audit: the index of the record in the chain, the hash of the record before it, every member of one audit event, and the hash of all of them. It makes the line that is written, and reads and re-hashes a line when a chain is verified.
/// </summary>
/// <remarks>
/// <para>
/// <b>The formats.</b> A record of an event that has a protocol, an operation name or an access, which only the event of a typed operation has, is of the second format and signs the three members after the reason code. Every other record is of the
/// first format, byte for byte as it was before the second existed. A line carries no member that names its format: the members that it has say which it is, and the format tag, which is part of the hash, is the one of those members, so a record that
/// gains or loses them, or is turned into one of the other format, does not verify.
/// </para>
/// <para>
/// <b>The hash.</b> SHA-256 over the 32 bytes of the hash before it followed by the canonical bytes of the record: a fixed format tag, the index, and then every member of the event in a fixed order. A text is its length (four bytes, big-endian) and its strict UTF-8 bytes (a text that is
/// not valid Unicode is refused, never replaced), a missing text is the length 0xFFFFFFFF, a number is eight bytes big-endian, the dry-run marker is one byte. The lengths and the fixed order make the bytes unambiguous, so two different records can never give the same bytes. The timestamp is the
/// UTC time in the round-trip form with seven decimals, the enumerations are their names, the duration is its ticks. The index is the index of the chain, never <see cref="AuditEvent.Sequence"/>, which is one of the hashed members.
/// </para>
/// <para>
/// <b>The line.</b> One JSON object with the members index, previousHash, the members of the event and hash, always in that order, followed by a line feed. The three members of the second format are all there or none is, one without a value as
/// JSON null, and at least one has a value. A line longer than <see cref="MAX_RECORD_BYTES"/> is refused when it is made and is not a record when it is read. Reading is strict:
/// the members must be exactly these, once each, in this order, with these types, and nothing may follow the object, so no text that is not hashed can ride along on a line that verifies.
/// </para>
/// </remarks>
internal sealed class ChainRecord
{
	/// <summary>The longest record, in bytes, without its line ending.</summary>
	internal const int MAX_RECORD_BYTES = 16384;

	private const string FORMAT = "GoldBull.NetTiller.AuditChain/1";

	private const string TYPED_FORMAT = "GoldBull.NetTiller.AuditChain/2";

	private const uint MISSING = 0xFFFFFFFF;

	private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private byte[] _line = [];

	private ChainRecord()
	{
	}

	/// <summary>Gets the index of the record in the chain.</summary>
	/// <value>The zero-based position.</value>
	internal long Index { get; private init; }

	/// <summary>Gets the hash of the record before this one, as the record names it.</summary>
	/// <value>64 hexadecimal digits.</value>
	internal string PreviousHash { get; private init; } = string.Empty;

	/// <summary>Gets the hash of this record, as the record carries it.</summary>
	/// <value>64 hexadecimal digits.</value>
	internal string Hash { get; private set; } = string.Empty;

	private string Timestamp { get; init; } = string.Empty;

	private string Kind { get; init; } = string.Empty;

	private string Host { get; init; } = string.Empty;

	private int Port { get; init; }

	private string DeviceType { get; init; } = string.Empty;

	private string Identity { get; init; } = string.Empty;

	private string? CredentialDomain { get; init; }

	private string? Transport { get; init; }

	private int CommandCount { get; init; }

	private bool IsDryRun { get; init; }

	private string Outcome { get; init; } = string.Empty;

	private string? FailureKind { get; init; }

	private long Sequence { get; init; }

	private string? Actor { get; init; }

	private string? ReasonCode { get; init; }

	private string? Protocol { get; init; }

	private string? OperationName { get; init; }

	private string? Access { get; init; }

	private long DurationTicks { get; init; }

	// Whether the record is of the second format: the writer and the reader know it from the same three members, so a record has one form only.
	private bool IsTyped => Protocol is not null || OperationName is not null || Access is not null;

	/// <summary>Makes the record of an event.</summary>
	/// <param name="index">The index of the record in the chain.</param>
	/// <param name="previousHash">The hash of the record before it, or the hash of the genesis for the first.</param>
	/// <param name="auditEvent">The event.</param>
	/// <returns>The record, with its hash and its line.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="EncoderFallbackException">A text of the event is not valid Unicode.</exception>
	/// <exception cref="InvalidOperationException">The line would be longer than <see cref="MAX_RECORD_BYTES"/>.</exception>
	internal static ChainRecord Create(long index, string previousHash, AuditEvent auditEvent)
	{
		ArgumentNullException.ThrowIfNull(previousHash);
		ArgumentNullException.ThrowIfNull(auditEvent);

		ChainRecord record = new()
		{
			Index = index,
			PreviousHash = previousHash,
			Timestamp = auditEvent.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
			Kind = auditEvent.Kind.ToString(),
			Host = auditEvent.Host,
			Port = auditEvent.Port,
			DeviceType = auditEvent.DeviceType,
			Identity = auditEvent.Identity,
			CredentialDomain = auditEvent.CredentialDomain,
			Transport = auditEvent.TransportName,
			CommandCount = auditEvent.CommandCount,
			IsDryRun = auditEvent.IsDryRun,
			Outcome = auditEvent.Outcome.ToString(),
			FailureKind = auditEvent.FailureKind?.ToString(),
			Sequence = auditEvent.Sequence,
			Actor = auditEvent.Actor,
			ReasonCode = auditEvent.ReasonCode,
			Protocol = auditEvent.Protocol,
			OperationName = auditEvent.OperationName,
			Access = auditEvent.Access?.ToString(),
			DurationTicks = auditEvent.Duration.Ticks,
		};
		record.Hash = record.ComputeHash(previousHash);
		record._line = record.Write();
		if (record._line.Length > MAX_RECORD_BYTES + 1)
		{
			throw new InvalidOperationException("The record is longer than a record of the audit chain may be.");
		}

		return record;
	}

	/// <summary>Reads one line, strictly.</summary>
	/// <param name="line">The bytes of the line, without its line ending.</param>
	/// <param name="record">The record, when the line is one.</param>
	/// <returns><see langword="true"/> when the line is a record of the chain; <see langword="false"/> for anything else, whatever way it is wrong.</returns>
	internal static bool TryRead(ReadOnlySpan<byte> line, [NotNullWhen(true)] out ChainRecord? record)
	{
		record = null;
		try
		{
			Utf8JsonReader reader = new(line, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false, MaxDepth = 1 });
			if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject
				|| !TryLong(ref reader, "index", out long index)
				|| !TryText(ref reader, "previousHash", nullable: false, out string? previousHash)
				|| !TryText(ref reader, "timestamp", nullable: false, out string? timestamp)
				|| !TryText(ref reader, "kind", nullable: false, out string? kind)
				|| !TryText(ref reader, "host", nullable: false, out string? host)
				|| !TryInt(ref reader, "port", out int port)
				|| !TryText(ref reader, "deviceType", nullable: false, out string? deviceType)
				|| !TryText(ref reader, "identity", nullable: false, out string? identity)
				|| !TryText(ref reader, "credentialDomain", nullable: true, out string? credentialDomain)
				|| !TryText(ref reader, "transport", nullable: true, out string? transport)
				|| !TryInt(ref reader, "commandCount", out int commandCount)
				|| !TryFlag(ref reader, "isDryRun", out bool isDryRun)
				|| !TryText(ref reader, "outcome", nullable: false, out string? outcome)
				|| !TryText(ref reader, "failureKind", nullable: true, out string? failureKind)
				|| !TryLong(ref reader, "sequence", out long sequence)
				|| !TryText(ref reader, "actor", nullable: true, out string? actor)
				|| !TryText(ref reader, "reasonCode", nullable: true, out string? reasonCode)
				|| !TryTypedMembers(ref reader, out string? protocol, out string? operationName, out string? access)
				|| !TryLong(ref reader, "durationTicks", out long durationTicks)
				|| !TryText(ref reader, "hash", nullable: false, out string? hash)
				|| !reader.Read() || reader.TokenType != JsonTokenType.EndObject
				|| reader.Read())
			{
				return false;
			}

			record = new ChainRecord
			{
				Index = index,
				PreviousHash = previousHash!,
				Timestamp = timestamp!,
				Kind = kind!,
				Host = host!,
				Port = port,
				DeviceType = deviceType!,
				Identity = identity!,
				CredentialDomain = credentialDomain,
				Transport = transport,
				CommandCount = commandCount,
				IsDryRun = isDryRun,
				Outcome = outcome!,
				FailureKind = failureKind,
				Sequence = sequence,
				Actor = actor,
				ReasonCode = reasonCode,
				Protocol = protocol,
				OperationName = operationName,
				Access = access,
				DurationTicks = durationTicks,
				Hash = hash!,
			};
			return true;
		}
		catch (Exception ex) when (ex is JsonException or InvalidOperationException)
		{
			return false;
		}
	}

	/// <summary>Gets the line that is written for the record.</summary>
	/// <returns>The JSON object and a line feed. The array is the record's own and must not be changed.</returns>
	internal byte[] ToLine() => _line;

	/// <summary>Computes the hash that the record must carry when the record before it has a hash.</summary>
	/// <param name="previousHash">The hash of the record before it, as the chain holds it: 64 hexadecimal digits.</param>
	/// <returns>64 lowercase hexadecimal digits.</returns>
	/// <exception cref="EncoderFallbackException">A text of the record is not valid Unicode.</exception>
	internal string ComputeHash(string previousHash)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		hash.AppendData(Convert.FromHexString(previousHash));
		AppendText(hash, IsTyped ? TYPED_FORMAT : FORMAT);
		AppendNumber(hash, Index);
		AppendText(hash, Timestamp);
		AppendText(hash, Kind);
		AppendText(hash, Host);
		AppendNumber(hash, Port);
		AppendText(hash, DeviceType);
		AppendText(hash, Identity);
		AppendText(hash, CredentialDomain);
		AppendText(hash, Transport);
		AppendNumber(hash, CommandCount);
		hash.AppendData([IsDryRun ? (byte)1 : (byte)0]);
		AppendText(hash, Outcome);
		AppendText(hash, FailureKind);
		AppendNumber(hash, Sequence);
		AppendText(hash, Actor);
		AppendText(hash, ReasonCode);
		if (IsTyped)
		{
			AppendText(hash, Protocol);
			AppendText(hash, OperationName);
			AppendText(hash, Access);
		}

		AppendNumber(hash, DurationTicks);
		return Convert.ToHexStringLower(hash.GetHashAndReset());
	}

	private static void AppendText(IncrementalHash hash, string? text)
	{
		Span<byte> length = stackalloc byte[sizeof(uint)];
		if (text is null)
		{
			BinaryPrimitives.WriteUInt32BigEndian(length, MISSING);
			hash.AppendData(length);
			return;
		}

		byte[] bytes = _strict.GetBytes(text);
		BinaryPrimitives.WriteUInt32BigEndian(length, (uint)bytes.Length);
		hash.AppendData(length);
		hash.AppendData(bytes);
	}

	private static void AppendNumber(IncrementalHash hash, long number)
	{
		Span<byte> bytes = stackalloc byte[sizeof(long)];
		BinaryPrimitives.WriteInt64BigEndian(bytes, number);
		hash.AppendData(bytes);
	}

	// The three members of the second format, when the next member is the first of them. They are not there in a record of the first format, and a record that has them all null is of neither: the writer never makes one.
	private static bool TryTypedMembers(ref Utf8JsonReader reader, out string? protocol, out string? operationName, out string? access)
	{
		protocol = null;
		operationName = null;
		access = null;

		Utf8JsonReader ahead = reader;
		if (!TryName(ref ahead, "protocol"))
		{
			return true;
		}

		return TryText(ref reader, "protocol", nullable: true, out protocol)
			&& TryText(ref reader, "operationName", nullable: true, out operationName)
			&& TryText(ref reader, "access", nullable: true, out access)
			&& (protocol is not null || operationName is not null || access is not null);
	}

	private static bool TryName(ref Utf8JsonReader reader, string name) => reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals(name);

	private static bool TryLong(ref Utf8JsonReader reader, string name, out long value)
	{
		value = 0;
		return TryName(ref reader, name) && reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out value) && IsCanonical(reader.ValueSpan, value);
	}

	private static bool TryInt(ref Utf8JsonReader reader, string name, out int value)
	{
		value = 0;
		return TryName(ref reader, name) && reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out value) && IsCanonical(reader.ValueSpan, value);
	}

	// A number is read only in the one form that the writer uses (no minus zero, no leading zeros, no fraction, no exponent, no plus sign), so that no text that the hash does not cover can ride along on a record that verifies.
	private static bool IsCanonical(ReadOnlySpan<byte> token, long value)
	{
		Span<byte> canonical = stackalloc byte[20];
		return Utf8Formatter.TryFormat(value, canonical, out int written) && token.SequenceEqual(canonical[..written]);
	}

	private static bool TryFlag(ref Utf8JsonReader reader, string name, out bool value)
	{
		value = false;
		if (!TryName(ref reader, name) || !reader.Read() || reader.TokenType is not (JsonTokenType.True or JsonTokenType.False))
		{
			return false;
		}

		value = reader.TokenType == JsonTokenType.True;
		return true;
	}

	private static bool TryText(ref Utf8JsonReader reader, string name, bool nullable, out string? value)
	{
		value = null;
		if (!TryName(ref reader, name) || !reader.Read())
		{
			return false;
		}

		if (reader.TokenType == JsonTokenType.Null)
		{
			return nullable;
		}

		if (reader.TokenType != JsonTokenType.String)
		{
			return false;
		}

		value = reader.GetString();
		return true;
	}

	private byte[] Write()
	{
		ArrayBufferWriter<byte> buffer = new(512);
		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartObject();
			writer.WriteNumber("index", Index);
			writer.WriteString("previousHash", PreviousHash);
			writer.WriteString("timestamp", Timestamp);
			writer.WriteString("kind", Kind);
			writer.WriteString("host", Host);
			writer.WriteNumber("port", Port);
			writer.WriteString("deviceType", DeviceType);
			writer.WriteString("identity", Identity);
			writer.WriteString("credentialDomain", CredentialDomain);
			writer.WriteString("transport", Transport);
			writer.WriteNumber("commandCount", CommandCount);
			writer.WriteBoolean("isDryRun", IsDryRun);
			writer.WriteString("outcome", Outcome);
			writer.WriteString("failureKind", FailureKind);
			writer.WriteNumber("sequence", Sequence);
			writer.WriteString("actor", Actor);
			writer.WriteString("reasonCode", ReasonCode);
			if (IsTyped)
			{
				writer.WriteString("protocol", Protocol);
				writer.WriteString("operationName", OperationName);
				writer.WriteString("access", Access);
			}

			writer.WriteNumber("durationTicks", DurationTicks);
			writer.WriteString("hash", Hash);
			writer.WriteEndObject();
		}

		buffer.Write("\n"u8);
		return buffer.WrittenSpan.ToArray();
	}
}

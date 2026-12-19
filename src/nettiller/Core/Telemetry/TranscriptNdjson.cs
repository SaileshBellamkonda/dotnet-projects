// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.NetTiller.Core.Governance;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The transcript format, version 1: newline-delimited JSON in UTF-8 without a byte order mark.
/// </summary>
/// <remarks>
/// <para>
/// The first line of a file is the header <c>{"schema":"goldbull.nettiller.transcript/1","kind":"cli","deviceType":"linux","sessionId":"...","segment":1}</c>; every other line is one event
/// <c>{"t":12.345,"d":"read","x":"text"}</c> where <c>t</c> is the offset from the start of the session in milliseconds, <c>d</c> is <c>write</c>, <c>read</c>, <c>close</c> or <c>error</c>, and <c>x</c> is the scrubbed text
/// (left out when empty). An event whose text was cut carries <c>"cut":n</c>, the original length in characters: the writer cuts text above its limit, and an entry that declares an original length greater than its text
/// (<see cref="TranscriptEntry.OriginalLength"/>) is written with that length. The last line of a transcript that hit its size limit is <c>{"end":"size-limit"}</c>. All text is
/// JSON-escaped, so an entry can never start a new line, and non-ASCII characters are escaped, so a file is plain ASCII.
/// </para>
/// <para>
/// The same model is read by <see cref="TranscriptReader"/>, which refuses what this description does not allow; a change to it is a new schema version.
/// </para>
/// </remarks>
internal static class TranscriptNdjson
{
	/// <summary>The value of the end marker of a transcript that reached its size limit.</summary>
	internal const string END_SIZE_LIMIT = "size-limit";

	/// <summary>The bytes the writer of a segment keeps free for the end marker.</summary>
	internal const int END_MARKER_RESERVE = 64;

	/// <summary>The bytes of a header, at most: the keys, a 32 character GUID and a 32 character device type.</summary>
	internal const int HEADER_ALLOWANCE = 512;

	/// <summary>The bytes of an entry besides its text, at most: the keys, the offset and the length of a cut.</summary>
	internal const int ENTRY_OVERHEAD = 128;

	/// <summary>The bytes of an entry of typed messages besides its text, at most: a correlation of escaped characters and the operation name come on top.</summary>
	internal const int TYPED_ENTRY_OVERHEAD = ENTRY_OVERHEAD + (MAX_CORRELATION_CHARS * MAX_BYTES_PER_CHAR) + OperationNames.MAX_LENGTH + 16;

	/// <summary>The most characters of a correlation.</summary>
	internal const int MAX_CORRELATION_CHARS = 128;

	/// <summary>The most bytes one character takes in the JSON text: an escaped control character or a surrogate pair half is six.</summary>
	internal const int MAX_BYTES_PER_CHAR = 6;

	/// <summary>The most characters of one line that the reader accepts: the largest entry the sink can write (a million characters of six bytes each) with room for its keys.</summary>
	internal const int MAX_LINE_CHARS = 8 * 1024 * 1024;

	/// <summary>The message of the refusal of a transcript that has no header line.</summary>
	internal const string NO_HEADER_MESSAGE = "The transcript has no header line.";

	/// <summary>The message of the refusal of a header that names another schema than the one this reader understands.</summary>
	internal const string UNSUPPORTED_SCHEMA_MESSAGE = "The transcript header names a schema that this reader does not support.";

	/// <summary>The message of the refusal of a header that is malformed, or whose values are not valid.</summary>
	internal const string HEADER_INVALID_MESSAGE = "The transcript header is not valid.";

	/// <summary>The message of the refusal of an event line that is malformed, or whose values are not valid.</summary>
	internal const string ENTRY_INVALID_MESSAGE = "A transcript line is not valid.";

	/// <summary>The message of the refusal of a line with a field that the format does not define.</summary>
	internal const string UNKNOWN_FIELD_MESSAGE = "A transcript line holds a field that the format does not define.";

	/// <summary>The message of the refusal of a transcript that goes on after its end marker.</summary>
	internal const string AFTER_END_MESSAGE = "The transcript holds content after its end marker.";

	/// <summary>The message of the refusal of a blank line between the lines of a transcript.</summary>
	internal const string BLANK_LINE_MESSAGE = "The transcript holds a blank line between its lines.";

	/// <summary>The message of the refusal of a line longer than the reader accepts.</summary>
	internal const string LINE_TOO_LONG_MESSAGE = "A transcript line is longer than the reader accepts.";

	/// <summary>The message of the refusal of bytes that are not valid UTF-8.</summary>
	internal const string ENCODING_INVALID_MESSAGE = "The transcript is not valid UTF-8 text.";

	/// <summary>The message of the refusal of files whose headers name different sessions, kinds or device types.</summary>
	internal const string SESSION_MISMATCH_MESSAGE = "The transcript files do not belong to one session.";

	/// <summary>The message of the refusal of a file that belongs to another session than the one requested.</summary>
	internal const string REQUESTED_SESSION_MESSAGE = "A transcript file belongs to another session than the requested one.";

	/// <summary>The message of the refusal of files whose segment numbers are not 1 to n.</summary>
	internal const string SEGMENT_GAP_MESSAGE = "The transcript files are not the segments 1 to n without a gap or a repeat.";

	/// <summary>The message of the failure to find a file of the requested session.</summary>
	internal const string NO_FILES_MESSAGE = "The directory holds no transcript file of the session.";

	/// <summary>The largest offset in whole milliseconds that a time span holds.</summary>
	private const decimal MAX_OFFSET_MILLISECONDS = 922_337_203_685_477m;

	/// <summary>Gets the name of a kind in the header.</summary>
	internal static string KindName(TranscriptKind kind) => kind == TranscriptKind.Rpc ? "rpc" : "cli";

	/// <summary>Gets the name of a direction in an event.</summary>
	internal static string DirectionName(TranscriptDirection direction) => direction switch
	{
		TranscriptDirection.Write => "write",
		TranscriptDirection.Read => "read",
		TranscriptDirection.Close => "close",
		TranscriptDirection.Error => "error",
		_ => "error",
	};

	/// <summary>Writes the header line of a file.</summary>
	/// <param name="writer">The JSON writer, bound to a buffer.</param>
	/// <param name="buffer">The buffer; a newline is appended.</param>
	/// <param name="session">The session.</param>
	/// <param name="segment">The one-based number of the file.</param>
	internal static void WriteHeader(Utf8JsonWriter writer, ArrayBufferWriter<byte> buffer, TranscriptSessionInfo session, int segment)
	{
		writer.Reset(buffer);
		writer.WriteStartObject();
		writer.WriteString("schema", session.Kind == TranscriptKind.Rpc ? TranscriptReader.SCHEMA_V2 : TranscriptReader.SCHEMA);
		writer.WriteString("kind", KindName(session.Kind));
		writer.WriteString("deviceType", NetTillerTagValues.DeviceType(session.DeviceType));
		writer.WriteString("sessionId", session.SessionId.ToString("N", CultureInfo.InvariantCulture));
		writer.WriteNumber("segment", segment);
		writer.WriteEndObject();
		writer.Flush();
		buffer.Write("\n"u8);
	}

	/// <summary>Writes one event line.</summary>
	/// <param name="writer">The JSON writer, bound to a buffer.</param>
	/// <param name="buffer">The buffer; a newline is appended.</param>
	/// <param name="entry">The entry.</param>
	/// <param name="maxChars">The most characters of text to write.</param>
	/// <param name="kind">The kind of the session: only a session of typed messages writes the correlation and the operation name.</param>
	internal static void WriteEntry(Utf8JsonWriter writer, ArrayBufferWriter<byte> buffer, in TranscriptEntry entry, int maxChars, TranscriptKind kind = TranscriptKind.Cli)
	{
		string text = entry.Text ?? string.Empty;

		// An entry that was cut before (it was read from a transcript) declares the length it had; a declared length that is not greater than the text is no cut.
		int originalLength = Math.Max(entry.OriginalLength ?? 0, text.Length);
		if (text.Length > maxChars)
		{
			text = CutWithoutSplittingAPair(text, maxChars);
		}

		text = ReplaceUnpairedSurrogates(text);

		writer.Reset(buffer);
		writer.WriteStartObject();
		writer.WriteNumber("t", Math.Round(Math.Max(0, entry.Offset.TotalMilliseconds), 3));
		writer.WriteString("d", DirectionName(entry.Direction));
		if (kind == TranscriptKind.Rpc)
		{
			if (OperationNames.IsValid(entry.Operation))
			{
				writer.WriteString("o", entry.Operation);
			}

			if (BoundCorrelation(entry.Correlation) is { } correlation)
			{
				writer.WriteString("c", correlation);
			}
		}

		if (text.Length > 0)
		{
			writer.WriteString("x", text);
		}

		if (originalLength > text.Length)
		{
			writer.WriteNumber("cut", originalLength);
		}

		writer.WriteEndObject();
		writer.Flush();
		buffer.Write("\n"u8);
	}

	// The correlation as a file can hold it and the reader accepts it, or null when there is none.
	internal static string? BoundCorrelation(string? correlation)
	{
		if (string.IsNullOrEmpty(correlation))
		{
			return null;
		}

		string bounded = correlation.Length > MAX_CORRELATION_CHARS ? CutWithoutSplittingAPair(correlation, MAX_CORRELATION_CHARS) : correlation;
		bounded = ReplaceUnpairedSurrogates(bounded);
		return bounded.Any(char.IsControl) ? string.Create(bounded.Length, bounded, static (destination, source) =>
		{
			for (int index = 0; index < source.Length; index++)
			{
				destination[index] = char.IsControl(source[index]) ? '\uFFFD' : source[index];
			}
		}) : bounded;
	}

	/// <summary>Writes the end marker line.</summary>
	/// <param name="writer">The JSON writer, bound to a buffer.</param>
	/// <param name="buffer">The buffer; a newline is appended.</param>
	/// <param name="reason">The reason: <see cref="END_SIZE_LIMIT"/>.</param>
	internal static void WriteEnd(Utf8JsonWriter writer, ArrayBufferWriter<byte> buffer, string reason)
	{
		writer.Reset(buffer);
		writer.WriteStartObject();
		writer.WriteString("end", reason);
		writer.WriteEndObject();
		writer.Flush();
		buffer.Write("\n"u8);
	}

	/// <summary>Reads the header line of a file.</summary>
	/// <param name="line">The line as UTF-8, without its line end.</param>
	/// <param name="segment">The one-based number of the file, from the header.</param>
	/// <returns>The session the header describes.</returns>
	/// <exception cref="InvalidDataException">The header is not valid; the message is fixed text and quotes nothing of the line.</exception>
	internal static TranscriptSessionInfo ParseHeader(ReadOnlyMemory<byte> line, out int segment)
	{
		try
		{
			using JsonDocument document = ParseDocument(line, HEADER_INVALID_MESSAGE);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema"u8, out JsonElement schema) || schema.ValueKind != JsonValueKind.String)
			{
				throw new InvalidDataException(HEADER_INVALID_MESSAGE);
			}

			// The schema is judged before anything else: a header of another version may have fields this version does not know.
			bool isSecond = schema.ValueEquals(TranscriptReader.SCHEMA_V2);
			if (!isSecond && !schema.ValueEquals(TranscriptReader.SCHEMA))
			{
				throw new InvalidDataException(UNSUPPORTED_SCHEMA_MESSAGE);
			}

			bool hasSchema = false;
			bool hasKind = false;
			bool hasDeviceType = false;
			bool hasSessionId = false;
			bool hasSegment = false;
			TranscriptKind kind = TranscriptKind.Cli;
			string? deviceType = null;
			Guid sessionId = Guid.Empty;
			int segmentNumber = 0;
			foreach (JsonProperty property in root.EnumerateObject())
			{
				if (property.NameEquals("schema"u8))
				{
					Require(!hasSchema, HEADER_INVALID_MESSAGE);
					hasSchema = true;
				}
				else if (property.NameEquals("kind"u8))
				{
					Require(!hasKind && TryReadKind(property.Value, isSecond, out kind), HEADER_INVALID_MESSAGE);
					hasKind = true;
				}
				else if (property.NameEquals("deviceType"u8))
				{
					Require(!hasDeviceType && property.Value.ValueKind == JsonValueKind.String, HEADER_INVALID_MESSAGE);
					deviceType = property.Value.GetString();
					Require(!string.IsNullOrEmpty(deviceType), HEADER_INVALID_MESSAGE);
					hasDeviceType = true;
				}
				else if (property.NameEquals("sessionId"u8))
				{
					Require(!hasSessionId && property.Value.ValueKind == JsonValueKind.String && Guid.TryParseExact(property.Value.GetString(), "N", out sessionId), HEADER_INVALID_MESSAGE);
					hasSessionId = true;
				}
				else if (property.NameEquals("segment"u8))
				{
					Require(!hasSegment && property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out segmentNumber) && segmentNumber >= 1, HEADER_INVALID_MESSAGE);
					hasSegment = true;
				}
				else
				{
					throw new InvalidDataException(UNKNOWN_FIELD_MESSAGE);
				}
			}

			Require(hasKind && hasDeviceType && hasSessionId && hasSegment, HEADER_INVALID_MESSAGE);
			segment = segmentNumber;
			return new TranscriptSessionInfo { SessionId = sessionId, DeviceType = deviceType!, Kind = kind };
		}
		catch (InvalidOperationException)
		{
			// A string with an escape that is not valid text: the exception would quote it.
			throw new InvalidDataException(HEADER_INVALID_MESSAGE);
		}
	}

	/// <summary>Reads an event line of a file: an entry, or the end marker.</summary>
	/// <param name="line">The line as UTF-8, without its line end.</param>
	/// <param name="kind">The kind of the session: only a session of typed messages reads a correlation and an operation name.</param>
	/// <param name="entry">The entry, when the line is one; otherwise the default value.</param>
	/// <returns><see langword="true"/> when the line is the end marker; <see langword="false"/> when it is an entry.</returns>
	/// <exception cref="InvalidDataException">The line is not valid; the message is fixed text and quotes nothing of the line.</exception>
	internal static bool ParseEvent(ReadOnlyMemory<byte> line, TranscriptKind kind, out TranscriptEntry entry)
	{
		entry = default;
		try
		{
			using JsonDocument document = ParseDocument(line, ENTRY_INVALID_MESSAGE);
			JsonElement root = document.RootElement;
			Require(root.ValueKind == JsonValueKind.Object, ENTRY_INVALID_MESSAGE);

			bool hasOffset = false;
			bool hasDirection = false;
			bool hasText = false;
			bool hasCut = false;
			bool hasEnd = false;
			bool isTyped = kind == TranscriptKind.Rpc;
			string? correlation = null;
			string? operation = null;
			TimeSpan offset = TimeSpan.Zero;
			TranscriptDirection direction = TranscriptDirection.Read;
			string? text = null;
			int cut = 0;
			foreach (JsonProperty property in root.EnumerateObject())
			{
				if (property.NameEquals("t"u8))
				{
					Require(!hasOffset && TryReadOffset(property.Value, out offset), ENTRY_INVALID_MESSAGE);
					hasOffset = true;
				}
				else if (property.NameEquals("d"u8))
				{
					Require(!hasDirection && TryReadDirection(property.Value, out direction), ENTRY_INVALID_MESSAGE);
					hasDirection = true;
				}
				else if (property.NameEquals("x"u8))
				{
					Require(!hasText && property.Value.ValueKind == JsonValueKind.String, ENTRY_INVALID_MESSAGE);
					text = property.Value.GetString();
					hasText = true;
				}
				else if (property.NameEquals("cut"u8))
				{
					Require(!hasCut && property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out cut), ENTRY_INVALID_MESSAGE);
					hasCut = true;
				}
				else if (isTyped && property.NameEquals("c"u8))
				{
					Require(correlation is null && property.Value.ValueKind == JsonValueKind.String, ENTRY_INVALID_MESSAGE);
					correlation = property.Value.GetString()!;
					Require(correlation.Length is > 0 and <= MAX_CORRELATION_CHARS && !correlation.Any(char.IsControl), ENTRY_INVALID_MESSAGE);
				}
				else if (isTyped && property.NameEquals("o"u8))
				{
					Require(operation is null && property.Value.ValueKind == JsonValueKind.String, ENTRY_INVALID_MESSAGE);
					operation = property.Value.GetString();
					Require(OperationNames.IsValid(operation), ENTRY_INVALID_MESSAGE);
				}
				else if (property.NameEquals("end"u8))
				{
					Require(!hasEnd && property.Value.ValueKind == JsonValueKind.String && property.Value.ValueEquals(END_SIZE_LIMIT), ENTRY_INVALID_MESSAGE);
					hasEnd = true;
				}
				else
				{
					throw new InvalidDataException(UNKNOWN_FIELD_MESSAGE);
				}
			}

			if (hasEnd)
			{
				Require(!hasOffset && !hasDirection && !hasText && !hasCut && correlation is null && operation is null, ENTRY_INVALID_MESSAGE);
				return true;
			}

			// The writer records a cut only for text it shortened, so the original length is always greater than the text that is left.
			Require(hasOffset && hasDirection && (!hasCut || cut > (text?.Length ?? 0)), ENTRY_INVALID_MESSAGE);
			entry = new TranscriptEntry(offset, direction, text) { OriginalLength = hasCut ? cut : null, Correlation = correlation, Operation = operation };
			return false;
		}
		catch (InvalidOperationException)
		{
			// A string with an escape that is not valid text: the exception would quote it.
			throw new InvalidDataException(ENTRY_INVALID_MESSAGE);
		}
	}

	/// <summary>Parses one line as a JSON document, and refuses it with a fixed message when it is not one.</summary>
	/// <param name="line">The line as UTF-8.</param>
	/// <param name="message">The message of the refusal.</param>
	/// <returns>The document, which the caller disposes.</returns>
	private static JsonDocument ParseDocument(ReadOnlyMemory<byte> line, string message)
	{
		try
		{
			// No comments, no trailing commas, and no nesting beyond what the format uses: the exception of a malformed line quotes the position and the bytes, so it is not passed on.
			return JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 4 });
		}
		catch (JsonException)
		{
			throw new InvalidDataException(message);
		}
	}

	/// <summary>Refuses the line with a fixed message when a condition does not hold.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="message">The message of the refusal.</param>
	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidDataException(message);
		}
	}

	private static bool TryReadKind(JsonElement value, bool isSecond, out TranscriptKind kind)
	{
		kind = TranscriptKind.Cli;
		if (value.ValueKind != JsonValueKind.String)
		{
			return false;
		}

		if (isSecond && value.ValueEquals("rpc"u8))
		{
			kind = TranscriptKind.Rpc;
			return true;
		}

		return value.ValueEquals("cli"u8);
	}

	private static bool TryReadDirection(JsonElement value, out TranscriptDirection direction)
	{
		direction = TranscriptDirection.Read;
		if (value.ValueKind != JsonValueKind.String)
		{
			return false;
		}

		if (value.ValueEquals("write"u8))
		{
			direction = TranscriptDirection.Write;
			return true;
		}

		if (value.ValueEquals("read"u8))
		{
			return true;
		}

		if (value.ValueEquals("close"u8))
		{
			direction = TranscriptDirection.Close;
			return true;
		}

		direction = TranscriptDirection.Error;
		return value.ValueEquals("error"u8);
	}

	/// <summary>Reads an offset in milliseconds to the tick, without a floating point conversion that could land a tick off.</summary>
	/// <param name="value">The JSON number.</param>
	/// <param name="offset">The offset.</param>
	/// <returns><see langword="true"/> when the value is a number from zero up to the largest time span.</returns>
	private static bool TryReadOffset(JsonElement value, out TimeSpan offset)
	{
		offset = TimeSpan.Zero;
		if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out decimal milliseconds) || milliseconds < 0m || milliseconds > MAX_OFFSET_MILLISECONDS)
		{
			return false;
		}

		offset = TimeSpan.FromTicks(decimal.ToInt64(decimal.Round(milliseconds * TimeSpan.TicksPerMillisecond, MidpointRounding.AwayFromZero)));
		return true;
	}

	/// <summary>Cuts text to a length without leaving half of a surrogate pair at the end.</summary>
	internal static string CutWithoutSplittingAPair(string text, int maxChars)
	{
		int length = maxChars;
		if (length > 0 && char.IsHighSurrogate(text[length - 1]))
		{
			length--;
		}

		return text[..length];
	}

	/// <summary>Replaces every surrogate that has no partner with the replacement character, because the JSON writer refuses text that is not valid UTF-16.</summary>
	private static string ReplaceUnpairedSurrogates(string text)
	{
		for (int index = 0; index < text.Length; index++)
		{
			char c = text[index];
			if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
			{
				index++;
			}
			else if (char.IsSurrogate(c))
			{
				return string.Create(text.Length, text, static (destination, source) =>
				{
					for (int position = 0; position < source.Length; position++)
					{
						char current = source[position];
						if (char.IsHighSurrogate(current) && position + 1 < source.Length && char.IsLowSurrogate(source[position + 1]))
						{
							destination[position] = current;
							destination[position + 1] = source[position + 1];
							position++;
						}
						else
						{
							destination[position] = char.IsSurrogate(current) ? '\uFFFD' : current;
						}
					}
				});
			}
		}

		return text;
	}
}

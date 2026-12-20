// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Reads and writes the YANG data of a message (RFC 8040 section 5.2), with fixed limits of size and depth. A payload is checked for being well-formed and, in XML, for its namespace; its content is not judged against a module.
/// </summary>
/// <remarks>
/// Nothing is deserialized into objects and no document type is read. The exceptions have fixed messages and no inner exception, because the parsers quote the input in theirs.
/// </remarks>
internal static class RestConfPayloadCodec
{
	private const int MAX_DEPTH = 64;

	private const int CHUNK = 16 * 1024;

	private const string RESTCONF_NAMESPACE = "urn:ietf:params:xml:ns:yang:ietf-restconf";

	private const string TOO_LARGE = "The response of the device is larger than RestConfOptions.MaxResponseBytes.";

	private const string MALFORMED = "The response of the device is not a well-formed document of its content type.";

	private const string BAD_BODY = "The body is not a well-formed document of its encoding within the size and depth limits.";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	// RFC 7951 section 4: the members of an object have unique names.
	private static readonly JsonDocumentOptions _json = new() { MaxDepth = MAX_DEPTH, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false, AllowDuplicateProperties = false };

	/// <summary>Reads the body of a response, and stops as soon as it is over the limit.</summary>
	/// <param name="body">The body.</param>
	/// <param name="declaredLength">The <c>Content-Length</c> of the response, or <see langword="null"/>. It can only refuse a body early: nothing is sized by it and the bytes that arrive are counted.</param>
	/// <param name="maxBytes">The limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the bytes of the body.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">The body is, or is declared, larger than the limit.</exception>
	internal static async Task<ReadOnlyMemory<byte>> ReadAsync(Stream body, long? declaredLength, int maxBytes, CancellationToken cancellationToken)
	{
		if (declaredLength > maxBytes)
		{
			throw new DeviceOutputLimitExceededException(TOO_LARGE);
		}

		ArrayBufferWriter<byte> read = new();
		while (true)
		{
			// One byte past the limit is enough to know that the body is over it.
			Memory<byte> buffer = read.GetMemory(1)[..];
			buffer = buffer[..Math.Min(Math.Min(buffer.Length, CHUNK), maxBytes + 1 - read.WrittenCount)];
			int count = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			if (count == 0)
			{
				return read.WrittenMemory;
			}

			read.Advance(count);
			if (read.WrittenCount > maxBytes)
			{
				throw new DeviceOutputLimitExceededException(TOO_LARGE);
			}
		}
	}

	/// <summary>Reads the body of a response into a payload.</summary>
	/// <param name="body">The bytes of the body.</param>
	/// <param name="contentType">The <c>Content-Type</c> of the response.</param>
	/// <param name="maxBytes">The limit.</param>
	/// <returns>The payload, without a byte order mark.</returns>
	/// <exception cref="DeviceProtocolException">The type was not asked for or the body is not a well-formed document of it.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The body is larger than the limit.</exception>
	internal static RestConfPayload Decode(ReadOnlyMemory<byte> body, string? contentType, int maxBytes)
	{
		if (body.Length > maxBytes)
		{
			throw new DeviceOutputLimitExceededException(TOO_LARGE);
		}

		RestConfEncoding encoding = RestConfMediaTypes.EncodingOf(contentType);
		if (body.Span.StartsWith(Encoding.UTF8.Preamble))
		{
			body = body[Encoding.UTF8.Preamble.Length..];
		}

		string? content = Utf8.IsValid(body.Span) ? _utf8.GetString(body.Span) : null;
		return content is not null && IsWellFormed(content, body, encoding)
			? new() { Encoding = encoding, Content = content }
			: throw new DeviceProtocolException(MALFORMED);
	}

	/// <summary>Writes the body of a request, after checking it.</summary>
	/// <param name="payload">The payload of the caller.</param>
	/// <param name="maxBytes">The limit.</param>
	/// <returns>The UTF-8 bytes to send.</returns>
	/// <exception cref="ArgumentException">The payload is not a well-formed document of its encoding within the limits; the message never repeats it.</exception>
	internal static ReadOnlyMemory<byte> Encode(RestConfPayload payload, int maxBytes)
	{
		ArgumentNullException.ThrowIfNull(payload);
		ArgumentNullException.ThrowIfNull(payload.Content, nameof(payload));

		// A character is at least one byte, so a text that is longer than the limit is refused before it is encoded.
		if (Enum.IsDefined(payload.Encoding) && payload.Content.Length <= maxBytes)
		{
			byte[]? bytes = null;
			try
			{
				bytes = _utf8.GetBytes(payload.Content);
			}
			catch (EncoderFallbackException)
			{
				// An unpaired surrogate; refused below.
			}

			if (bytes is not null && bytes.Length <= maxBytes && IsWellFormed(payload.Content, bytes, payload.Encoding))
			{
				return bytes;
			}
		}

		throw new ArgumentException(BAD_BODY, nameof(payload));
	}

	/// <summary>Gets the members of a JSON payload that <see cref="Decode"/> returned or <see cref="Encode"/> accepted.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The document, which the caller disposes.</returns>
	internal static JsonDocument ParseJson(RestConfPayload payload) => JsonDocument.Parse(payload.Content, _json);

	/// <summary>Gets the root element of an XML payload that <see cref="Decode"/> returned or <see cref="Encode"/> accepted.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The element.</returns>
	internal static XElement ParseXml(RestConfPayload payload)
	{
		using XmlReader reader = Reader(payload.Content);
		return XElement.Load(reader);
	}

	private static bool IsWellFormed(string content, ReadOnlyMemory<byte> bytes, RestConfEncoding encoding)
	{
		try
		{
			return encoding == RestConfEncoding.Json ? IsJson(bytes) : IsXml(content);
		}
		catch (Exception ex) when (ex is JsonException or XmlException or InvalidOperationException)
		{
			// InvalidOperationException: an escaped surrogate without its pair.
			return false;
		}
	}

	// RFC 7951 section 4 and RFC 8040 section 5.2: the body is an object. Every string is read once, because the parser checks its escapes only then.
	private static bool IsJson(ReadOnlyMemory<byte> bytes)
	{
		using JsonDocument document = JsonDocument.Parse(bytes, _json);
		Utf8JsonReader reader = new(bytes.Span, new JsonReaderOptions { MaxDepth = MAX_DEPTH });
		while (reader.Read())
		{
			if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName && reader.ValueIsEscaped)
			{
				_ = reader.GetString();
			}
		}

		return document.RootElement.ValueKind == JsonValueKind.Object;
	}

	// The element stands in the namespace of its module (RFC 7950); the ietf-restconf module has the four that are named here.
	private static bool IsXml(string content)
	{
		using XmlReader reader = Reader(content);
		_ = reader.MoveToContent();
		bool namespaced = reader.NamespaceURI.Length > 0
			&& (reader.NamespaceURI != RESTCONF_NAMESPACE || reader.LocalName is "data" or "restconf" or "errors" or "yang-library-version");
		while (reader.Read())
		{
			if (reader.Depth >= MAX_DEPTH)
			{
				return false;
			}
		}

		return namespaced;
	}

	private static XmlReader Reader(string content) => XmlReader.Create(
		new StringReader(content),
		new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = content.Length + 1L, MaxCharactersFromEntities = 1024 });
}

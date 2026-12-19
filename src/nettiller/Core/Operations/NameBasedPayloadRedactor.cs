// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Xml;

using GoldBull.NetTiller.Core.Endpoints;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Redacts a payload by the names of its elements, attributes and properties, and by the secret values that a <see cref="SecretMasker"/> holds.
/// </summary>
/// <remarks>
/// <para>
/// In XML, the content of an element whose local name is listed is replaced by <see cref="SecretMasker.MASK"/>, with all the attributes of that element, and so is the value of an attribute with a listed name.
/// In JSON, the value of a property with a listed name is replaced, whatever its kind. Every other text and value is masked for the registered secrets, and so are JSON property names.
/// A <see cref="PayloadFormat.Text"/> payload gets the masking of registered secrets only. XML comments and processing instructions are dropped.
/// </para>
/// <para>
/// This is best effort: a secret under a name that is not listed, or inside free text, is found only when it is registered with the masker.
/// </para>
/// <para>
/// A payload is withheld (<see cref="OperationPayload.Withheld"/>) when it is not valid in its format, has a document type declaration, is nested more than 64 levels deep or is longer than 1,048,576 characters.
/// No entity is expanded and nothing outside the payload is read. The first withheld payload of each protocol in the process is logged as a warning.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "Payload redaction is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed partial class NameBasedPayloadRedactor : IPayloadRedactor
{
	private const int MAX_INPUT_CHARS = 1024 * 1024;

	private const int MAX_DEPTH = 64;

	private const int MAX_WARNED_PROTOCOLS = 64;

	private const string XMLNS_NAMESPACE = "http://www.w3.org/2000/xmlns/";

	private const string UNKNOWN_PROTOCOL = "unknown";

	// What the redactor of a protocol returns can be longer than what it was given: a writer escapes a character as up to six.
	private const int MAX_REDACTED_CHARS = 8 * MAX_INPUT_CHARS;

	private static readonly ConcurrentDictionary<string, bool> _warned = new(StringComparer.Ordinal);

	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly HashSet<string> _names;

	private readonly SecretMasker _masker;

	private readonly ILogger _logger;

	private readonly int _maxInputChars = MAX_INPUT_CHARS;

	/// <summary>Initializes a new instance of the <see cref="NameBasedPayloadRedactor"/> class.</summary>
	/// <param name="options">The names to mask. They are read once, here.</param>
	/// <param name="masker">The secret values to mask.</param>
	/// <param name="logger">The logger of the warning about a withheld payload, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="masker"/> is <see langword="null"/>.</exception>
	public NameBasedPayloadRedactor(PayloadRedactionOptions options, SecretMasker masker, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(masker);

		_names = new HashSet<string>(options.RedactedNames.Select(Fold), StringComparer.OrdinalIgnoreCase);
		_masker = masker;
		_logger = logger ?? NullLogger.Instance;
	}

	private NameBasedPayloadRedactor(SecretMasker masker, ILogger logger)
	{
		_names = [];
		_masker = masker;
		_logger = logger;
		_maxInputChars = MAX_REDACTED_CHARS;
	}

	// The masking of secrets alone, over a payload that the redactor of a protocol already returned.
	internal static NameBasedPayloadRedactor ForSecretsOnly(SecretMasker masker, ILogger logger) => new(masker, logger);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong, the payload is withheld; the input must never come back.")]
	public OperationPayload Redact(OperationPayload payload, PayloadRedactionContext context)
	{
		ArgumentNullException.ThrowIfNull(payload);
		ArgumentNullException.ThrowIfNull(context);

		string content = payload.Content ?? string.Empty;
		try
		{
			if (content.Length <= _maxInputChars)
			{
				string? redacted = payload.Format switch
				{
					PayloadFormat.Text => _masker.Mask(content),
					PayloadFormat.Json => RedactJson(content),
					PayloadFormat.Xml => RedactXml(content),
					_ => null,
				};
				if (redacted is not null)
				{
					return new OperationPayload(payload.Format, redacted);
				}
			}
		}
		catch (Exception)
		{
			// The exception is not logged: a parser message can quote the payload.
			return Withhold(context, content);
		}

		return Withhold(context, content);
	}

	private OperationPayload Withhold(PayloadRedactionContext context, string content)
	{
		Warn(context.Protocol);
		return OperationPayload.Withheld(Encoding.UTF8.GetByteCount(content));
	}

	private static string Fold(string name) => name.Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal);

	// A JSON member can carry the module it comes from ("module:name") and an annotation marker ("@name").
	private bool IsRedacted(string name) => _names.Contains(Fold(name[(name.LastIndexOf(':') + 1)..].TrimStart('@')));

	private string RedactJson(string content)
	{
		Utf8JsonReader reader = new(_strictUtf8.GetBytes(content), new JsonReaderOptions { MaxDepth = MAX_DEPTH });
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			while (reader.Read())
			{
				switch (reader.TokenType)
				{
					case JsonTokenType.StartObject:
						writer.WriteStartObject();
						break;
					case JsonTokenType.EndObject:
						writer.WriteEndObject();
						break;
					case JsonTokenType.StartArray:
						writer.WriteStartArray();
						break;
					case JsonTokenType.EndArray:
						writer.WriteEndArray();
						break;
					case JsonTokenType.PropertyName:
						string name = reader.GetString()!;
						writer.WritePropertyName(_masker.Mask(name));
						if (IsRedacted(name))
						{
							writer.WriteStringValue(SecretMasker.MASK);
							reader.Skip();
						}

						break;
					case JsonTokenType.String:
						writer.WriteStringValue(_masker.Mask(reader.GetString()));
						break;
					case JsonTokenType.Number:
						if (_masker.ContainsSecret(Encoding.UTF8.GetString(reader.ValueSpan)))
						{
							writer.WriteStringValue(SecretMasker.MASK);
						}
						else
						{
							writer.WriteRawValue(reader.ValueSpan);
						}

						break;
					case JsonTokenType.True:
					case JsonTokenType.False:
						writer.WriteBooleanValue(reader.GetBoolean());
						break;
					default:
						// Only null is left: comments are refused by the reader.
						writer.WriteNullValue();
						break;
				}
			}
		}

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}

	private string? RedactXml(string content)
	{
		XmlReaderSettings readerSettings = new()
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			MaxCharactersInDocument = _maxInputChars,
			MaxCharactersFromEntities = 1024,
		};
		XmlWriterSettings writerSettings = new() { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize };

		StringBuilder output = new();
		StringBuilder text = new();
		using (StringReader source = new(content))
		using (XmlReader reader = XmlReader.Create(source, readerSettings))
		using (XmlWriter writer = XmlWriter.Create(output, writerSettings))
		{
			// The depth of the listed element whose content is being left out, or -1.
			int hidden = -1;
			while (reader.Read())
			{
				if (reader.Depth >= MAX_DEPTH && reader.NodeType == XmlNodeType.Element)
				{
					return null;
				}

				if (hidden >= 0)
				{
					if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == hidden)
					{
						hidden = -1;
						writer.WriteEndElement();
					}

					continue;
				}

				switch (reader.NodeType)
				{
					case XmlNodeType.Element:
						FlushText(writer, text);
						int depth = reader.Depth;
						bool empty = reader.IsEmptyElement;
						bool listed = IsRedacted(reader.LocalName);
						writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
						if (!WriteAttributes(reader, writer, listed))
						{
							return null;
						}

						if (empty)
						{
							writer.WriteEndElement();
						}
						else if (listed)
						{
							writer.WriteString(SecretMasker.MASK);
							hidden = depth;
						}

						break;
					case XmlNodeType.EndElement:
						FlushText(writer, text);
						writer.WriteEndElement();
						break;
					case XmlNodeType.Text:
					case XmlNodeType.CDATA:
					case XmlNodeType.Whitespace:
					case XmlNodeType.SignificantWhitespace:
						// Text is collected until the next element, so a secret that a CDATA section or a comment splits is still found.
						if (reader.Depth > 0)
						{
							_ = text.Append(reader.Value);
						}

						break;
					default:
						break;
				}
			}
		}

		return output.ToString();
	}

	private void FlushText(XmlWriter writer, StringBuilder text)
	{
		if (text.Length > 0)
		{
			writer.WriteString(_masker.Mask(text.ToString()));
			_ = text.Clear();
		}
	}

	private bool WriteAttributes(XmlReader reader, XmlWriter writer, bool listedElement)
	{
		while (reader.MoveToNextAttribute())
		{
			string value = reader.Value;
			if (reader.NamespaceURI == XMLNS_NAMESPACE)
			{
				// A namespace cannot be rewritten without changing the names that use it, so a secret in one withholds the payload.
				if (_masker.ContainsSecret(value))
				{
					return false;
				}
			}
			else
			{
				value = listedElement || IsRedacted(reader.LocalName) ? SecretMasker.MASK : _masker.Mask(value);
			}

			writer.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, value);
		}

		return true;
	}

	private void Warn(string? protocol)
	{
		string bounded = protocol is not null && ProtocolKeys.IsValid(protocol) ? protocol : UNKNOWN_PROTOCOL;
		if (_warned.Count < MAX_WARNED_PROTOCOLS && _warned.TryAdd(bounded, value: true))
		{
			LogPayloadWithheld(_logger, bounded);
		}
	}

	[LoggerMessage(NetTillerLogEvents.Governance.PAYLOAD_WITHHELD, LogLevel.Warning, "A payload could not be redacted and was withheld. Later ones of the protocol are withheld without a message. Protocol={Protocol}.", EventName = "PayloadWithheld")]
	internal static partial void LogPayloadWithheld(ILogger logger, string protocol);
}

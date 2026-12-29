// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The one reader of XML in the package, for what a device sends and for what a caller passes in: no document type, no resolver, and fixed limits.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6241 sections 3 and 3.2 (UTF-8, well-formed, no document type declaration).</para>
/// <para>
/// A document is walked once, forward only, before anything else looks at it, so that no tree is built of a document that breaks a limit. A failure has a fixed message and no inner exception, as the text of an
/// <see cref="XmlException"/> quotes the document.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetConfXml
{
	/// <summary>The deepest nesting of elements.</summary>
	internal const int MAX_DEPTH = 256;

	/// <summary>The most elements of one document.</summary>
	internal const int MAX_ELEMENTS = 1_000_000;

	/// <summary>The most attributes of one element, namespace declarations included.</summary>
	internal const int MAX_ATTRIBUTES = 256;

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Checks a message of a device and reads it.</summary>
	/// <typeparam name="T">What is read from the message.</typeparam>
	/// <param name="message">The message in UTF-8.</param>
	/// <param name="maxBytes">The most bytes of the message.</param>
	/// <param name="parse">Reads from a reader over the message; comments and processing instructions are not shown to it.</param>
	/// <returns>What <paramref name="parse"/> returns.</returns>
	/// <exception cref="DeviceProtocolException">The message is no acceptable document.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The message is longer than <paramref name="maxBytes"/>.</exception>
	internal static T Read<T>(ReadOnlyMemory<byte> message, int maxBytes, Func<XmlReader, T> parse)
	{
		if (message.Length > maxBytes)
		{
			throw new DeviceOutputLimitExceededException(string.Create(CultureInfo.InvariantCulture, $"A NETCONF message is longer than the limit of {maxBytes} bytes."));
		}

		ReadOnlyMemory<byte> document = message.Span.StartsWith(Encoding.UTF8.Preamble) ? message[Encoding.UTF8.Preamble.Length..] : message;
		byte[] bytes = document.ToArray();
		try
		{
			using (XmlReader reader = Open(bytes, maxBytes, skipInstructions: true))
			{
				if (!IsWithinLimits(reader, refuseInstructions: false))
				{
					throw Unacceptable();
				}
			}

			using XmlReader again = Open(bytes, maxBytes, skipInstructions: true);
			return parse(again);
		}
		catch (Exception ex) when (ex is XmlException or DecoderFallbackException)
		{
			throw Unacceptable();
		}
	}

	/// <summary>Checks that a text of a caller is one well-formed element within the limits, so that it cannot change the message that it is put into.</summary>
	/// <param name="xml">The text.</param>
	/// <param name="maxBytes">The most characters of the text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The text is not one element, or holds a document type, a processing instruction or a declaration.</exception>
	internal static void CheckPayload(string xml, int maxBytes)
	{
		ArgumentNullException.ThrowIfNull(xml);

		try
		{
			using XmlReader reader = XmlReader.Create(new StringReader(xml), Settings(maxBytes, skipInstructions: false));
			if (xml.Length <= maxBytes && IsWithinLimits(reader, refuseInstructions: true))
			{
				return;
			}
		}
		catch (XmlException)
		{
			// The text of the exception quotes the payload, so it is not kept.
		}

		throw new DeviceUnsupportedException("The XML of the request is not one well-formed element within the limits, without a document type, a processing instruction or a declaration.");
	}

	/// <summary>Opens a reader with the settings of the package over a text that <see cref="CheckPayload"/> accepted.</summary>
	/// <param name="xml">The text.</param>
	/// <param name="maxBytes">The most characters of the text.</param>
	/// <returns>The reader.</returns>
	internal static XmlReader OpenPayload(string xml, int maxBytes) => XmlReader.Create(new StringReader(xml), Settings(maxBytes, skipInstructions: false));

	private static DeviceProtocolException Unacceptable() => new("The NETCONF message is not an acceptable XML document.");

	// The bytes are decoded here, strictly, so that a declaration cannot choose another encoding and a broken sequence is not replaced.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader closes its input, and a memory stream holds nothing to release.")]
	private static XmlReader Open(byte[] document, int maxBytes, bool skipInstructions) =>
		XmlReader.Create(new StreamReader(new MemoryStream(document, writable: false), _utf8, detectEncodingFromByteOrderMarks: false), Settings(maxBytes, skipInstructions));

	private static XmlReaderSettings Settings(int maxBytes, bool skipInstructions) => new()
	{
		DtdProcessing = DtdProcessing.Prohibit,
		XmlResolver = null,
		MaxCharactersInDocument = maxBytes,
		MaxCharactersFromEntities = 1024,
		IgnoreComments = true,
		IgnoreProcessingInstructions = skipInstructions,
		CloseInput = true,
	};

	private static bool IsWithinLimits(XmlReader reader, bool refuseInstructions)
	{
		int elements = 0;
		while (reader.Read())
		{
			if (reader.NodeType == XmlNodeType.Element && (++elements > MAX_ELEMENTS || reader.Depth >= MAX_DEPTH || reader.AttributeCount > MAX_ATTRIBUTES))
			{
				return false;
			}

			if (refuseInstructions && reader.NodeType is XmlNodeType.ProcessingInstruction or XmlNodeType.XmlDeclaration)
			{
				return false;
			}
		}

		return elements > 0;
	}
}

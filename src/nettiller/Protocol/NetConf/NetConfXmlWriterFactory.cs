// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Writes the messages of a client: the <c>hello</c> and the <c>rpc</c> envelope. The names of the elements are constants, and a text of a caller is written only as data or after <see cref="NetConfXml.CheckPayload"/>.
/// </summary>
/// <remarks>Specification: RFC 6241 sections 4.1 and 8.1 and appendix B.</remarks>
internal static class NetConfXmlWriterFactory
{
	private const int MAX_MESSAGE_ID_LENGTH = 4095;

	private static readonly XmlWriterSettings _settings = new()
	{
		Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
		OmitXmlDeclaration = true,
	};

	/// <summary>Writes the <c>hello</c> of a client, which carries no session id.</summary>
	/// <param name="capabilities">The capability URIs.</param>
	/// <returns>The message in UTF-8.</returns>
	internal static byte[] Hello(IReadOnlyList<string> capabilities) => Write(writer =>
	{
		writer.WriteStartElement("hello", NetConfNamespaces.BASE);
		writer.WriteStartElement("capabilities", NetConfNamespaces.BASE);
		foreach (string capability in capabilities)
		{
			writer.WriteElementString("capability", NetConfNamespaces.BASE, capability);
		}

		writer.WriteEndElement();
		writer.WriteEndElement();
	});

	/// <summary>Writes an <c>rpc</c> around one operation.</summary>
	/// <param name="messageId">The message-id, 1 to 4095 characters.</param>
	/// <param name="operation">Writes the operation element.</param>
	/// <returns>The message in UTF-8.</returns>
	/// <exception cref="ArgumentException"><paramref name="messageId"/> is empty or too long.</exception>
	internal static byte[] Rpc(string messageId, Action<XmlWriter> operation)
	{
		ArgumentException.ThrowIfNullOrEmpty(messageId);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(messageId.Length, MAX_MESSAGE_ID_LENGTH, nameof(messageId));

		return Write(writer =>
		{
			writer.WriteStartElement("rpc", NetConfNamespaces.BASE);
			writer.WriteAttributeString("message-id", messageId);
			operation(writer);
			writer.WriteEndElement();
		});
	}

	/// <summary>Copies a text of a caller, which has to be one element, at the position of the writer.</summary>
	/// <param name="writer">The writer of a message.</param>
	/// <param name="xml">The element of the caller.</param>
	/// <param name="maxBytes">The most characters of the text.</param>
	/// <exception cref="DeviceUnsupportedException">The text is refused by <see cref="NetConfXml.CheckPayload"/>.</exception>
	internal static void WritePayload(XmlWriter writer, string xml, int maxBytes)
	{
		NetConfXml.CheckPayload(xml, maxBytes);

		using XmlReader reader = NetConfXml.OpenPayload(xml, maxBytes);
		_ = reader.MoveToContent();
		writer.WriteNode(reader, defattr: true);
	}

	private static byte[] Write(Action<XmlWriter> content)
	{
		using MemoryStream stream = new();
		using (XmlWriter writer = XmlWriter.Create(stream, _settings))
		{
			content(writer);
		}

		return stream.ToArray();
	}
}

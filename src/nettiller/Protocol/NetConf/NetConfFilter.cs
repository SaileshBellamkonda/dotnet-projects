// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Which part of the data a read returns: a subtree filter or an XPath filter. A request names one of the two.
/// </summary>
/// <remarks>Specification: RFC 6241 sections 6 and 8.9.</remarks>
/// <example>
/// <code>
/// NetConfFilter filter = new()
/// {
///     XPath = "/if:interfaces/if:interface",
///     Namespaces = new Dictionary&lt;string, string&gt; { ["if"] = "urn:ietf:params:xml:ns:yang:ietf-interfaces" },
/// };
/// </code>
/// </example>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record NetConfFilter
{
	private const int MAX_XPATH_LENGTH = 4096;

	private const int MAX_NAMESPACES = 64;

	/// <summary>Gets the XML of a subtree filter: the elements that go inside the <c>filter</c> element.</summary>
	/// <value><see langword="null"/> (the default) for an XPath filter.</value>
	public string? Subtree { get; init; }

	/// <summary>Gets the expression of an XPath filter, which a device with the <c>:xpath</c> capability takes.</summary>
	/// <value><see langword="null"/> (the default) for a subtree filter.</value>
	public string? XPath { get; init; }

	/// <summary>Gets the namespaces of the prefixes that <see cref="XPath"/> uses.</summary>
	/// <value>Namespace names by prefix; empty by default.</value>
	public IReadOnlyDictionary<string, string> Namespaces { get; init; } = ReadOnlyDictionary<string, string>.Empty;

	/// <summary>Checks the filter before anything is sent.</summary>
	/// <param name="maxBytes">The limit of a message.</param>
	/// <exception cref="DeviceUnsupportedException">The filter is not one of the two kinds, or is not acceptable.</exception>
	internal void Validate(int maxBytes)
	{
		if ((Subtree is null) == (XPath is null))
		{
			throw new DeviceUnsupportedException("A NETCONF filter names a subtree or an XPath expression, one of the two.");
		}

		if (Subtree is not null)
		{
			// The wrapper has one root, so a text that closes it early is refused as not well-formed.
			NetConfXml.CheckPayload(Wrapped(), maxBytes);
			using XmlReader reader = NetConfXml.OpenPayload(Wrapped(), maxBytes);
			while (reader.Read())
			{
				if (reader.Depth == 1 && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
				{
					throw new DeviceUnsupportedException("A NETCONF subtree filter holds elements only.");
				}
			}
		}
		else if (XPath!.Length is 0 or > MAX_XPATH_LENGTH || XPath.Any(char.IsControl) || !IsXmlText(XPath) || Namespaces.Count > MAX_NAMESPACES || !Namespaces.All(IsDeclaration))
		{
			throw new DeviceUnsupportedException("The XPath expression or a namespace of the NETCONF filter is not acceptable.");
		}
	}

	/// <summary>Writes the <c>filter</c> element (RFC 6241 sections 6 and 8.9). The filter is checked before.</summary>
	/// <param name="writer">The writer, inside the element of the operation.</param>
	internal void Write(XmlWriter writer)
	{
		writer.WriteStartElement("filter", NetConfNamespaces.BASE);
		if (XPath is null)
		{
			writer.WriteAttributeString("type", "subtree");
			using XmlReader reader = NetConfXml.OpenPayload(Wrapped(), int.MaxValue);
			_ = reader.MoveToContent();
			_ = reader.Read();
			while (reader.Depth > 0)
			{
				writer.WriteNode(reader, defattr: true);
			}
		}
		else
		{
			writer.WriteAttributeString("type", "xpath");
			foreach ((string prefix, string name) in Namespaces)
			{
				writer.WriteAttributeString("xmlns", prefix, ns: null, name);
			}

			writer.WriteAttributeString("select", XPath);
		}

		writer.WriteEndElement();
	}

	// A lone surrogate, U+FFFE or U+FFFF cannot be written to XML.
	private static bool IsXmlText(string value)
	{
		try
		{
			_ = XmlConvert.VerifyXmlChars(value);
			return true;
		}
		catch (XmlException)
		{
			return false;
		}
	}

	private static bool IsDeclaration(KeyValuePair<string, string> entry)
	{
		if (entry.Key.StartsWith("xml", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(entry.Value) || entry.Value.Any(char.IsControl) || !IsXmlText(entry.Value))
		{
			return false;
		}

		try
		{
			_ = XmlConvert.VerifyNCName(entry.Key);
			return true;
		}
		catch (Exception ex) when (ex is XmlException or ArgumentException)
		{
			return false;
		}
	}

	private string Wrapped() => $"<filter>{Subtree}</filter>";

	/// <inheritdoc/>
	public override string ToString() => $"NetConfFilter {{ XPath = {XPath is not null}, Namespaces = {Namespaces.Count} }}";
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A checked configuration.</summary>
/// <param name="Elements">The top elements.</param>
/// <param name="Declarations">The namespace declarations that values inside them may use.</param>
/// <param name="Names">The distinct local names of the top elements.</param>
/// <param name="Operations">The nodes with an <c>operation</c> attribute, or 1.</param>
internal sealed record NetConfEdit(IReadOnlyList<XElement> Elements, IReadOnlyList<XAttribute> Declarations, IReadOnlyList<string> Names, int Operations);

/// <summary>Checks the configuration of an edit and writes <c>edit-config</c> (RFC 6241 section 7.2). The payload is parsed and written again, so it cannot add an element beside itself.</summary>
internal static class NetConfEditBuilder
{
	private static readonly XNamespace _base = NetConfNamespaces.BASE;

	private static readonly string[] _operations = ["merge", "replace", "create", "delete", "remove"];

	/// <summary>Checks a request before anything is connected.</summary>
	/// <param name="request">The request.</param>
	/// <param name="maxBytes">The limit of a message.</param>
	/// <returns>The checked configuration.</returns>
	/// <exception cref="DeviceUnsupportedException">The request is not acceptable; the message holds none of it.</exception>
	internal static NetConfEdit Prepare(NetConfEditRequest request, int maxBytes)
	{
		if (request.Target is not (NetConfDatastore.Running or NetConfDatastore.Candidate))
		{
			throw new DeviceUnsupportedException("A NETCONF edit targets the running or the candidate datastore.");
		}

		_ = request.DefaultOperation.Wire();
		_ = request.TestOption?.Wire();
		_ = request.ErrorOption?.Wire();

		if (request.ConfigXml is null || request.ConfigXml.Length > maxBytes)
		{
			throw Refused();
		}

		// The wrapper has one root, so a text that closes it early is refused as not well-formed.
		string wrapped = $"<w>{request.ConfigXml}</w>";
		NetConfXml.CheckPayload(wrapped, maxBytes + 7);
		using XmlReader reader = NetConfXml.OpenPayload(wrapped, maxBytes + 7);
		XElement container = XElement.Load(reader);

		// A config element of the caller is the one that is sent, so it is not wrapped in another.
		if (container.Elements().Take(2).ToArray() is [{ Name.LocalName: "config" } only] && (only.Name.Namespace == XNamespace.None || only.Name.Namespace == _base) && !HasText(container))
		{
			container = only;
		}

		XElement[] elements = [.. container.Elements()];
		if (elements.Length == 0 || HasText(container))
		{
			throw Refused();
		}

		int operations = 0;
		foreach (XElement element in elements.SelectMany(static top => top.DescendantsAndSelf()))
		{
			if (element.Name.Namespace == XNamespace.None || element.Name.Namespace == _base)
			{
				throw Refused();
			}

			foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
			{
				bool named = attribute.Name.LocalName == "operation";
				if (named || attribute.Name.Namespace == _base)
				{
					if (!named || attribute.Name.Namespace != _base || !_operations.Contains(attribute.Value, StringComparer.Ordinal))
					{
						throw Refused();
					}

					operations++;
				}
			}
		}

		return new(
			elements,
			[.. container.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration && attribute.Name.LocalName != "xmlns")],
			[.. elements.Select(static element => element.Name.LocalName).Distinct(StringComparer.Ordinal)],
			Math.Max(operations, 1));
	}

	/// <summary>Writes the <c>edit-config</c> element.</summary>
	internal static void Write(XmlWriter writer, NetConfEditRequest request, NetConfEdit edit)
	{
		writer.WriteStartElement("edit-config", NetConfNamespaces.BASE);
		writer.WriteStartElement("target", NetConfNamespaces.BASE);
		writer.WriteStartElement(request.Target.ElementName(), NetConfNamespaces.BASE);
		writer.WriteEndElement();
		writer.WriteEndElement();

		if (request.DefaultOperation != NetConfDefaultOperation.Merge)
		{
			writer.WriteElementString("default-operation", NetConfNamespaces.BASE, request.DefaultOperation.Wire());
		}

		if (request.TestOption is { } test)
		{
			writer.WriteElementString("test-option", NetConfNamespaces.BASE, test.Wire());
		}

		if (request.ErrorOption is { } error)
		{
			writer.WriteElementString("error-option", NetConfNamespaces.BASE, error.Wire());
		}

		writer.WriteStartElement("config", NetConfNamespaces.BASE);
		foreach (XAttribute declaration in edit.Declarations)
		{
			writer.WriteAttributeString("xmlns", declaration.Name.LocalName, ns: null, declaration.Value);
		}

		foreach (XElement element in edit.Elements)
		{
			element.WriteTo(writer);
		}

		writer.WriteEndElement();
		writer.WriteEndElement();
	}

	private static bool HasText(XElement element) => element.Nodes().OfType<XText>().Any(static text => !string.IsNullOrWhiteSpace(text.Value));

	private static DeviceUnsupportedException Refused() =>
		new("The configuration of the NETCONF edit is not acceptable: elements in a namespace of their own, within the size limit, with operation attributes of the base namespace only.");
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Xml;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>Writes a JSON value as XML, the reverse of <see cref="XmlJsonReader"/>.</summary>
internal static class XmlJsonWriter
{
	private const int MAX_DEPTH = 64;
	private const string ITEM_NAME = "item";
	private const string XMLNS_NAMESPACE = "http://www.w3.org/2000/xmlns/";

	/// <summary>Writes an XML document without a declaration.</summary>
	/// <param name="stream">Where to write, as UTF-8.</param>
	/// <param name="value">The value.</param>
	/// <param name="rootName">The name of the root, or <see langword="null"/> when the one member of <paramref name="value"/> is the root.</param>
	/// <param name="indented">Whether the text is indented.</param>
	/// <exception cref="StepFailureException">The value has no root, or holds something that XML cannot.</exception>
	public static void Write(Stream stream, JsonNode? value, string? rootName, bool indented)
	{
		JsonNode? content = value;
		string? name = rootName;
		if (name is null)
		{
			if (value is not JsonObject { Count: 1 } single || single.GetAt(0).Value is JsonArray)
			{
				throw Refusal.Because("XML needs one root element: give XmlRootName, or a value that is an object with one member which is not an array.");
			}

			(name, content) = single.GetAt(0);
		}

		XmlWriterSettings settings = new()
		{
			Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			Indent = indented,
			NewLineChars = "\n",
			NewLineHandling = NewLineHandling.Entitize,
			OmitXmlDeclaration = true,
		};
		try
		{
			using XmlWriter writer = XmlWriter.Create(stream, settings);
			WriteElement(writer, new XmlNamespaceManager(new NameTable()), name, content, 0);
		}
		catch (Exception exception) when (exception is XmlException or ArgumentException)
		{
			throw Refusal.Because("The value cannot be written as XML: a name, a namespace prefix or a character is not allowed.");
		}
	}

	private static void WriteElement(XmlWriter writer, XmlNamespaceManager namespaces, string name, JsonNode? content, int depth)
	{
		if (depth > MAX_DEPTH)
		{
			throw Refusal.Because("The value is nested too deeply.");
		}

		namespaces.PushScope();
		JsonObject? members = content as JsonObject;

		// The declarations come first, since they also name the namespace of the element itself
		foreach (KeyValuePair<string, JsonNode?> member in members ?? [])
		{
			if (member.Key is "@xmlns")
			{
				namespaces.AddNamespace(string.Empty, Text(member.Value));
			}
			else if (member.Key.StartsWith("@xmlns:", StringComparison.Ordinal))
			{
				namespaces.AddNamespace(XmlConvert.VerifyNCName(member.Key["@xmlns:".Length..]), Text(member.Value));
			}
		}

		(string prefix, string localName) = Split(name);
		writer.WriteStartElement(prefix, localName, Namespace(namespaces, prefix));

		if (members is not null)
		{
			WriteMembers(writer, namespaces, members, depth);
		}
		else if (content is JsonArray items && depth == 0)
		{
			foreach (JsonNode? item in items)
			{
				WriteElement(writer, namespaces, ITEM_NAME, item, depth + 1);
			}
		}
		else
		{
			writer.WriteString(Text(content));
		}

		writer.WriteEndElement();
		_ = namespaces.PopScope();
	}

	private static void WriteMembers(XmlWriter writer, XmlNamespaceManager namespaces, JsonObject members, int depth)
	{
		foreach (KeyValuePair<string, JsonNode?> member in members)
		{
			if (member.Key.StartsWith('@'))
			{
				WriteAttribute(writer, namespaces, member.Key[1..], Text(member.Value));
			}
		}

		if (members.TryGetPropertyValue("#text", out JsonNode? text))
		{
			writer.WriteString(Text(text));
		}

		foreach (KeyValuePair<string, JsonNode?> member in members)
		{
			if (member.Key.StartsWith('@') || member.Key is "#text")
			{
				continue;
			}

			if (member.Value is JsonArray repeated)
			{
				foreach (JsonNode? item in repeated)
				{
					WriteElement(writer, namespaces, member.Key, item, depth + 1);
				}
			}
			else
			{
				WriteElement(writer, namespaces, member.Key, member.Value, depth + 1);
			}
		}
	}

	private static void WriteAttribute(XmlWriter writer, XmlNamespaceManager namespaces, string name, string value)
	{
		(string prefix, string localName) = Split(name);
		if (prefix.Length == 0)
		{
			writer.WriteAttributeString(localName, localName is "xmlns" ? XMLNS_NAMESPACE : null, value);
		}
		else
		{
			writer.WriteAttributeString(prefix, localName, prefix is "xmlns" ? XMLNS_NAMESPACE : Namespace(namespaces, prefix), value);
		}
	}

	// Names are checked here, so that a name from the data cannot become markup
	private static (string Prefix, string LocalName) Split(string name)
	{
		int colon = name.IndexOf(':', StringComparison.Ordinal);
		return colon < 0
			? (string.Empty, XmlConvert.VerifyNCName(name))
			: (XmlConvert.VerifyNCName(name[..colon]), XmlConvert.VerifyNCName(name[(colon + 1)..]));
	}

	private static string Namespace(XmlNamespaceManager namespaces, string prefix)
		=> namespaces.LookupNamespace(prefix) ?? (prefix.Length == 0
			? string.Empty
			: throw Refusal.Because("The value cannot be written as XML: a namespace prefix is not declared."));

	private static string Text(JsonNode? value)
		=> value?.GetValueKind() switch
		{
			null or JsonValueKind.Null => string.Empty,
			JsonValueKind.String => value.ToString(),
			JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.ToJsonString(),
			_ => throw Refusal.Because("The value cannot be written as XML: an array or an object stands where XML takes text."),
		};
}

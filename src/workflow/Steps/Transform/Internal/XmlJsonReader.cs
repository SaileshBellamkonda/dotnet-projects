// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>
/// Reads XML into JSON: the root element is the only member of an object, attributes are <c>@name</c>, text beside attributes or elements is
/// <c>#text</c> and elements that repeat are an array. A document type definition is refused and nothing outside the text is read.
/// </summary>
internal static class XmlJsonReader
{
	// Each element can add an object and an array to the JSON, which the serializers take 64 levels of
	private const int MAX_DEPTH = 32;

	/// <summary>Reads an XML document.</summary>
	/// <param name="create">Makes the reader over the source, with the settings it is given.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the reading.</param>
	/// <returns>The object that holds the root element.</returns>
	/// <exception cref="StepFailureException">The source is not valid XML, holds a document type definition or is nested too deeply.</exception>
	public static JsonObject Read(Func<XmlReaderSettings, XmlReader> create, CancellationToken cancellationToken)
	{
		XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };
		try
		{
			using XmlReader reader = create(settings);
			JsonObject document = [];
			Stack<Element> open = new();
			while (reader.Read())
			{
				cancellationToken.ThrowIfCancellationRequested();
				switch (reader.NodeType)
				{
					case XmlNodeType.Element:
						if (open.Count >= MAX_DEPTH)
						{
							throw Refusal.Because($"The XML is nested more than {MAX_DEPTH} elements deep.");
						}

						Element element = new(reader.Name);
						bool empty = reader.IsEmptyElement;
						while (reader.MoveToNextAttribute())
						{
							element.Members ??= [];
							element.Members.Add("@" + reader.Name, JsonValue.Create(reader.Value));
						}

						if (empty)
						{
							Close(element, open, document);
						}
						else
						{
							open.Push(element);
						}

						break;

					case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when open.Count > 0:
						_ = open.Peek().Text.Append(reader.Value);
						break;

					case XmlNodeType.EndElement:
						Close(open.Pop(), open, document);
						break;

					default:
						break;
				}
			}

			return document;
		}
		catch (XmlException exception)
		{
			// The message of the parser can quote the source
			throw Refusal.Because(
				$"The source is not valid XML (line {exception.LineNumber}, position {exception.LinePosition}). A document type definition is not allowed.");
		}
	}

	private static void Close(Element element, Stack<Element> open, JsonObject document)
	{
		string text = element.Text.ToString();
		JsonNode value;
		if (element.Members is null)
		{
			value = JsonValue.Create(text);
		}
		else
		{
			// White space between child elements is layout
			if (element.HasChildren ? !string.IsNullOrWhiteSpace(text) : text.Length > 0)
			{
				element.Members.Add("#text", JsonValue.Create(text));
			}

			value = element.Members;
		}

		if (!open.TryPeek(out Element? parent))
		{
			document.Add(element.Name, value);
			return;
		}

		parent.HasChildren = true;
		parent.Members ??= [];
		if (!parent.Members.TryGetPropertyValue(element.Name, out JsonNode? existing))
		{
			parent.Members.Add(element.Name, value);
		}
		else if (existing is JsonArray repeated)
		{
			repeated.Add(value);
		}
		else
		{
			// Cleared first: a node that has a parent cannot be put into an array
			parent.Members[element.Name] = null;
			parent.Members[element.Name] = new JsonArray(existing, value);
		}
	}

	private sealed class Element(string name)
	{
		public string Name { get; } = name;

		public JsonObject? Members { get; set; }

		public StringBuilder Text { get; } = new();

		public bool HasChildren { get; set; }
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>Builds and reads SOAP envelopes. A document type definition is refused and nothing outside the text is read.</summary>
internal static class SoapEnvelope
{
	private const string SOAP11 = "http://schemas.xmlsoap.org/soap/envelope/";

	private const string SOAP12 = "http://www.w3.org/2003/05/soap-envelope";

	// Far more than a message needs, and little enough for code that walks a tree
	private const int MAX_DEPTH = 64;

	// The namespace declarations around an element that is taken out; each one is repeated on it
	private const int MAX_DECLARATIONS = 64;

	/// <summary>Builds the envelope of a request from its parsed fragments.</summary>
	/// <param name="request">The input of the step.</param>
	/// <returns>The envelope as UTF-8.</returns>
	/// <exception cref="ArgumentException">A fragment is not a sequence of XML elements.</exception>
	public static byte[] Build(HttpSoapRequestV1 request)
	{
		XNamespace soap = request.Version == HttpSoapVersion.Soap11 ? SOAP11 : SOAP12;
		List<XElement> body = Fragment(request.Body, "Body");
		XElement? header = request.SoapHeader is null ? null : new XElement(soap + "Header", Fragment(request.SoapHeader, "SoapHeader"));
		XElement envelope = new(
			soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", soap.NamespaceName), header, new XElement(soap + "Body", body));

		using MemoryStream stream = new();
		using (XmlWriter writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize }))
		{
			new XDocument(envelope).Save(writer);
		}

		return stream.ToArray();
	}

	/// <summary>Reads a reply.</summary>
	/// <param name="body">The bytes of the reply, which are not empty.</param>
	/// <param name="charset">The charset of its content type, which wins over what the bytes say.</param>
	/// <returns>The envelope element, or <see langword="null"/> when the reply is no SOAP envelope that may be read.</returns>
	public static XElement? Read(byte[] body, string? charset)
	{
		string? text = string.IsNullOrWhiteSpace(charset) ? null : HttpResultReader.Decode(body, charset);
		XmlReader Open()
		{
			XmlReaderSettings settings = Settings(ConformanceLevel.Document, body.Length);
			return text is null ? XmlReader.Create(new MemoryStream(body, writable: false), settings) : XmlReader.Create(new StringReader(text), settings);
		}

		try
		{
			using (XmlReader depth = Open())
			{
				if (IsTooDeep(depth))
				{
					return null;
				}
			}

			using XmlReader reader = Open();
			XElement? root = XDocument.Load(reader).Root;
			return root is { Name: { LocalName: "Envelope", NamespaceName: SOAP11 or SOAP12 } } && root.Element(root.Name.Namespace + "Body") is not null
				? root
				: null;
		}
		catch (Exception exception) when (exception is XmlException or ArgumentException or NotSupportedException)
		{
			// The message of the parser can quote the reply
			return null;
		}
	}

	/// <summary>Takes the secrets of a connection out of the text and the attribute values of an envelope.</summary>
	/// <param name="envelope">The envelope, which is changed.</param>
	/// <param name="redaction">The redaction.</param>
	/// <returns><see langword="false"/> when a name or a namespace holds a secret, which a name cannot be redacted to.</returns>
	public static bool TryRedact(XElement envelope, IConnectionRedaction redaction)
	{
		// The namespace of the envelope is the one of the standard, whatever words it shares with a secret
		string soap = envelope.Name.NamespaceName;

		// Many elements share a name or a namespace, and XML keeps one string for each, so it is searched once and not for each of them
		Dictionary<string, bool> searched = new(ReferenceEqualityComparer.Instance);
		bool Holds(string value)
		{
			if (!searched.TryGetValue(value, out bool holds))
			{
				holds = value != soap && !string.Equals(redaction.Redact(value), value, StringComparison.Ordinal);
				searched.Add(value, holds);
			}

			return holds;
		}

		foreach (XElement element in envelope.DescendantsAndSelf().ToList())
		{
			if (Holds(element.Name.LocalName) || Holds(element.Name.NamespaceName))
			{
				return false;
			}

			foreach (XAttribute attribute in element.Attributes())
			{
				if (Holds(attribute.Name.LocalName) || Holds(attribute.Name.NamespaceName) || (attribute.IsNamespaceDeclaration && Holds(attribute.Value)))
				{
					return false;
				}

				if (!attribute.IsNamespaceDeclaration)
				{
					attribute.Value = redaction.Redact(attribute.Value);
				}
			}

			RedactText(element, redaction);
		}

		return true;
	}

	/// <summary>Reads the fault of an envelope.</summary>
	/// <param name="envelope">The envelope, redacted with <see cref="TryRedact"/>.</param>
	/// <param name="redaction">Takes the secrets out of a value that child elements split.</param>
	/// <param name="maxLength">The most characters of the detail.</param>
	/// <param name="tooLarge">Makes the failure for a result above a limit.</param>
	/// <returns>The fault, or <see langword="null"/> when the body holds none.</returns>
	public static HttpSoapFaultV1? Fault(XElement envelope, IConnectionRedaction redaction, int maxLength, Func<Exception> tooLarge)
	{
		XNamespace soap = envelope.Name.Namespace;
		if (envelope.Element(soap + "Body")!.Element(soap + "Fault") is not { } fault)
		{
			return null;
		}

		bool isSoap11 = soap.NamespaceName == SOAP11;
		XElement? code = isSoap11 ? fault.Element("faultcode") : fault.Element(soap + "Code")?.Element(soap + "Value");
		XElement? reason = isSoap11 ? fault.Element("faultstring") : fault.Element(soap + "Reason")?.Element(soap + "Text");
		XElement? role = isSoap11 ? fault.Element("faultactor") : fault.Element(soap + "Role");
		XElement? detail = fault.Element(isSoap11 ? "detail" : soap + "Detail");

		// The value of an element joins the text around its child elements, which can put a secret together again
		string? Value(XElement? element) => element is { HasElements: true } ? redaction.Redact(element.Value) : element?.Value;

		return new HttpSoapFaultV1(
			Value(code)?.Trim() ?? string.Empty,
			Value(reason) ?? string.Empty,
			Value(role)?.Trim(),
			detail is null ? null : Write(detail, detail.Nodes(), soap, maxLength, tooLarge));
	}

	/// <summary>Writes the elements inside the SOAP body.</summary>
	/// <param name="envelope">The envelope.</param>
	/// <param name="maxLength">The most characters of the XML.</param>
	/// <param name="tooLarge">Makes the failure for a result above a limit.</param>
	/// <returns>The XML, or <see langword="null"/> when the body holds no element.</returns>
	public static string? Body(XElement envelope, int maxLength, Func<Exception> tooLarge)
	{
		XNamespace soap = envelope.Name.Namespace;
		XElement body = envelope.Element(soap + "Body")!;
		return Write(body, body.Elements(), soap, maxLength, tooLarge);
	}

	// A value can use a prefix that only an element around it declares, so an element that is taken out gets those declarations.
	// That repeats them for every element, so both their number and the length of the result are bounded
	private static string? Write(XElement parent, IEnumerable<XNode> nodes, XNamespace soap, int maxLength, Func<Exception> tooLarge)
	{
		// The nearest declaration of a prefix is the one that applies
		List<XAttribute> inherited = parent.AncestorsAndSelf()
			.SelectMany(static ancestor => ancestor.Attributes())
			.Where(static attribute => attribute.IsNamespaceDeclaration)
			.DistinctBy(static attribute => attribute.Name)
			.Where(attribute => attribute.Value != soap.NamespaceName)
			.ToList();
		if (inherited.Count > MAX_DECLARATIONS)
		{
			throw tooLarge();
		}

		StringBuilder text = new();
		XmlWriterSettings settings = new() { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment, NewLineHandling = NewLineHandling.Entitize };
		using (XmlWriter writer = XmlWriter.Create(text, settings))
		{
			foreach (XNode node in nodes)
			{
				if (node is not XElement element)
				{
					node.WriteTo(writer);
					continue;
				}

				XElement copy = new(element);
				foreach (XAttribute declaration in inherited.Where(declaration => element.Attribute(declaration.Name) is null))
				{
					copy.Add(new XAttribute(declaration));
				}

				copy.WriteTo(writer);
				writer.Flush();
				if (text.Length > maxLength)
				{
					throw tooLarge();
				}
			}
		}

		return text.Length > maxLength ? throw tooLarge() : text.Length == 0 ? null : text.ToString();
	}

	// Text and CDATA sections that follow each other are one text to a reader of the result, so they are searched as one
	private static void RedactText(XElement element, IConnectionRedaction redaction)
	{
		List<XNode> kept = [];
		List<XText> run = [];
		bool changed = false;
		foreach (XNode? node in element.Nodes().ToList().Append(null))
		{
			if (node is XText text)
			{
				run.Add(text);
				continue;
			}

			if (run.Count > 0)
			{
				string joined = string.Concat(run.Select(static part => part.Value));
				string redacted = redaction.Redact(joined);
				if (string.Equals(redacted, joined, StringComparison.Ordinal))
				{
					kept.AddRange(run);
				}
				else
				{
					kept.Add(new XText(redacted));
					changed = true;
				}

				run.Clear();
			}

			if (node is not null)
			{
				kept.Add(node);
			}
		}

		// Replaced as a whole: removing nodes one at a time walks the list for each of them
		if (changed)
		{
			element.RemoveNodes();
			element.Add(kept);
		}
	}

	private static List<XElement> Fragment(string xml, string member)
	{
		ArgumentException Refusal() => new(
			$"{member} must be XML elements that declare their namespaces, without text outside them, a document type definition or "
			+ $"more than {MAX_DEPTH} levels.");

		try
		{
			using (XmlReader depth = XmlReader.Create(new StringReader(xml), Settings(ConformanceLevel.Fragment, xml.Length)))
			{
				if (IsTooDeep(depth))
				{
					throw Refusal();
				}
			}

			List<XElement> elements = [];
			using XmlReader reader = XmlReader.Create(new StringReader(xml), Settings(ConformanceLevel.Fragment, xml.Length));
			_ = reader.Read();
			while (!reader.EOF)
			{
				if (reader.NodeType == XmlNodeType.Element)
				{
					elements.Add((XElement)XNode.ReadFrom(reader));
				}
				else if (reader.NodeType is XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.XmlDeclaration)
				{
					_ = reader.Read();
				}
				else
				{
					throw Refusal();
				}
			}

			return elements.Count > 0 ? elements : throw Refusal();
		}
		catch (XmlException)
		{
			// The message of the parser can quote the source
			throw Refusal();
		}
	}

	private static bool IsTooDeep(XmlReader reader)
	{
		while (reader.Read())
		{
			if (reader.NodeType == XmlNodeType.Element && reader.Depth >= MAX_DEPTH)
			{
				return true;
			}
		}

		return false;
	}

	private static XmlReaderSettings Settings(ConformanceLevel level, int length) => new()
	{
		ConformanceLevel = level,
		DtdProcessing = DtdProcessing.Prohibit,
		XmlResolver = null,
		IgnoreComments = true,
		IgnoreProcessingInstructions = true,
		MaxCharactersInDocument = length + 1L,
	};
}

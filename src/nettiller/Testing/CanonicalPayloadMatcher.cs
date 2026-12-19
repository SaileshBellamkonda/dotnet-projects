// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // typed messages are experimental

using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Compares messages by their canonical form. JSON and XML ignore insignificant white space and the order of properties and attributes (the order of array items and of elements counts); comments, processing instructions and
/// namespace prefixes of XML are ignored. The value at a volatile name (an element, an attribute or a property) is not compared, and a recorded value that is masked matches any value. Text payloads are compared without the
/// white space around them.
/// </summary>
/// <remarks>
/// A payload longer than a million characters, nested deeper than 64 levels, or that cannot be parsed (a document type declaration is refused) does not match.
/// </remarks>
[Experimental("GBNP0003", Message = "Typed message replay is experimental: no protocol package uses it yet and it may change in a minor release.")]
public sealed class CanonicalPayloadMatcher : IPayloadMatcher
{
	private const int MAX_CHARS = 1024 * 1024;

	private const int MAX_DEPTH = 64;

	private readonly HashSet<string> _volatile;

	/// <summary>Initializes a new instance of the <see cref="CanonicalPayloadMatcher"/> class.</summary>
	/// <param name="volatileNames">The names whose values are not compared, without regard to case; <see langword="null"/> for <see cref="DefaultVolatileNames"/>, empty to compare every value.</param>
	public CanonicalPayloadMatcher(IEnumerable<string>? volatileNames = null) => _volatile = new HashSet<string>(volatileNames ?? DefaultVolatileNames, StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the names whose values are not compared by default.</summary>
	/// <value><c>message-id</c>, <c>id</c>, <c>timestamp</c> and <c>time</c>.</value>
	public static IReadOnlyList<string> DefaultVolatileNames { get; } = Array.AsReadOnly(["message-id", "id", "timestamp", "time"]);

	/// <inheritdoc/>
	public bool Matches(OperationPayload recorded, OperationPayload actual)
	{
		ArgumentNullException.ThrowIfNull(recorded);
		ArgumentNullException.ThrowIfNull(actual);

		string expected = recorded.Content ?? string.Empty;
		string sent = actual.Content ?? string.Empty;
		if (expected.Length > MAX_CHARS || sent.Length > MAX_CHARS)
		{
			return false;
		}

		if (string.Equals(expected, SecretMasker.MASK, StringComparison.Ordinal))
		{
			return true;
		}

		try
		{
			switch (actual.Format)
			{
				case PayloadFormat.Json:
					JsonDocumentOptions options = new() { MaxDepth = MAX_DEPTH };
					using (JsonDocument left = JsonDocument.Parse(expected, options))
					using (JsonDocument right = JsonDocument.Parse(sent, options))
					{
						return Same(left.RootElement, right.RootElement);
					}

				case PayloadFormat.Xml:
					return Same(Load(expected), Load(sent), depth: 1);

				default:
					return string.Equals(expected.Trim(), sent.Trim(), StringComparison.Ordinal);
			}
		}
		catch (Exception ex) when (ex is JsonException or XmlException or ArgumentException)
		{
			return false;
		}
	}

	private static XElement Load(string text)
	{
		XmlReaderSettings settings = new()
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			MaxCharactersInDocument = MAX_CHARS,
			IgnoreComments = true,
			IgnoreProcessingInstructions = true,
			IgnoreWhitespace = true,
		};
		using StringReader source = new(text);
		using XmlReader reader = XmlReader.Create(source, settings);
		return XDocument.Load(reader).Root!;
	}

	private bool Same(JsonElement recorded, JsonElement actual)
	{
		if (recorded.ValueKind == JsonValueKind.String && recorded.ValueEquals(SecretMasker.MASK))
		{
			return true;
		}

		if (recorded.ValueKind != actual.ValueKind)
		{
			return false;
		}

		switch (recorded.ValueKind)
		{
			case JsonValueKind.Object:
				JsonProperty[] left = [.. recorded.EnumerateObject().OrderBy(static property => property.Name, StringComparer.Ordinal)];
				JsonProperty[] right = [.. actual.EnumerateObject().OrderBy(static property => property.Name, StringComparer.Ordinal)];
				return left.Length == right.Length && left.Zip(right).All(pair =>
					string.Equals(pair.First.Name, pair.Second.Name, StringComparison.Ordinal) && (_volatile.Contains(pair.First.Name) || Same(pair.First.Value, pair.Second.Value)));

			case JsonValueKind.Array:
				return recorded.GetArrayLength() == actual.GetArrayLength() && recorded.EnumerateArray().Zip(actual.EnumerateArray()).All(pair => Same(pair.First, pair.Second));

			case JsonValueKind.String:
				return string.Equals(recorded.GetString(), actual.GetString(), StringComparison.Ordinal);

			default:
				return string.Equals(recorded.GetRawText(), actual.GetRawText(), StringComparison.Ordinal);
		}
	}

	private bool Same(XElement recorded, XElement actual, int depth)
	{
		if (depth > MAX_DEPTH || recorded.Name != actual.Name)
		{
			return false;
		}

		XAttribute[] left = AttributesOf(recorded);
		XAttribute[] right = AttributesOf(actual);
		bool attributes = left.Length == right.Length && left.Zip(right).All(pair =>
			pair.First.Name == pair.Second.Name
			&& (_volatile.Contains(pair.First.Name.LocalName) || pair.First.Value == SecretMasker.MASK || string.Equals(pair.First.Value, pair.Second.Value, StringComparison.Ordinal)));
		if (!attributes)
		{
			return false;
		}

		if (_volatile.Contains(recorded.Name.LocalName) || (!recorded.HasElements && recorded.Value == SecretMasker.MASK))
		{
			return true;
		}

		XNode[] mine = [.. recorded.Nodes()];
		XNode[] theirs = [.. actual.Nodes()];
		return mine.Length == theirs.Length && mine.Zip(theirs).All(pair => pair switch
		{
			(XElement first, XElement second) => Same(first, second, depth + 1),
			(XText first, XText second) => string.Equals(first.Value.Trim(), second.Value.Trim(), StringComparison.Ordinal),
			_ => false,
		});
	}

	private static XAttribute[] AttributesOf(XElement element) =>
		[.. element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal)];
}

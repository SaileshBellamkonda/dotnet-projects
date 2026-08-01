// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Reads the string entries of a <c>.resx</c> file.
/// </summary>
/// <remarks>
/// Only plain <c>&lt;data name&gt;&lt;value&gt;</c> entries count. Entries that carry a <c>type</c> or <c>mimetype</c>
/// attribute (embedded files and serialized objects) are skipped, as are headers, schemas and comments. The text is taken
/// verbatim. The file is parsed with DTD processing prohibited and no resolver, so a hostile file cannot reach the network
/// or the disk.
/// </remarks>
internal static class ResxReader
{
	/// <summary>
	/// Reads the entries of a resx document.
	/// </summary>
	/// <param name="path">The file path, used for the location of every entry.</param>
	/// <param name="text">The file content.</param>
	/// <param name="entries">The entries read; empty when the document cannot be parsed.</param>
	/// <returns>What went wrong, or <see langword="null"/> when the document is valid.</returns>
	public static string? Read(string path, string text, out EquatableArray<TranslationEntry> entries)
	{
		entries = EquatableArray<TranslationEntry>.Empty;

		XDocument document;

		try
		{
			XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

			// A byte order mark that survived decoding is a character, which the XML parser would refuse before the prolog.
			using StringReader stringReader = new(text.TrimStart('\uFEFF'));
			using XmlReader reader = XmlReader.Create(stringReader, settings);

			document = XDocument.Load(reader, LoadOptions.SetLineInfo);
		}
		catch (XmlException exception)
		{
			return exception.Message;
		}

		XElement? root = document.Root;

		if (root is null || root.Name.LocalName != "root")
		{
			return "the document has no <root> element";
		}

		List<TranslationEntry> found = [];

		foreach (XElement data in root.Elements().Where(element => element.Name.LocalName == "data"))
		{
			if (data.Attribute("type") is not null || data.Attribute("mimetype") is not null)
			{
				continue;
			}

			string? name = data.Attribute("name")?.Value;
			XElement? value = data.Elements().FirstOrDefault(element => element.Name.LocalName == "value");

			if (string.IsNullOrEmpty(name) || value is null)
			{
				continue;
			}

			found.Add(TranslationEntry.Create(name!, value.Value, GetLocation(path, data)));
		}

		entries = new EquatableArray<TranslationEntry>(found);

		return null;
	}

	private static LocationInfo GetLocation(string path, XElement element)
	{
		IXmlLineInfo lineInfo = element;
		LinePosition position = lineInfo.HasLineInfo()
			? new LinePosition(Math.Max(lineInfo.LineNumber - 1, 0), Math.Max(lineInfo.LinePosition - 1, 0))
			: default;

		return new LocationInfo(path, default, new LinePositionSpan(position, position));
	}
}

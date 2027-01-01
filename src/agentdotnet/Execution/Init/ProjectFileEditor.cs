// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// Adds items to an MSBuild file as text, so that the rest of the file stays byte for byte.
/// </summary>
internal static partial class ProjectFileEditor
{
	// Throws XmlException for a file that is not XML, and InvalidDataException for one without a closing Project tag.
	public static string Append(string text, string newLine, IReadOnlyList<string> elements)
	{
		_ = XDocument.Parse(text);
		Match? closing = RootEnd().Matches(text).LastOrDefault(static match => match.Groups["end"].Success);
		if (closing is null)
		{
			throw new InvalidDataException("The file has no closing </Project> tag.");
		}

		Match indented = Indentation().Match(text);
		string indent = indented.Success ? indented.Groups[1].Value : "  ";
		int lineStart = text.LastIndexOf('\n', closing.Index) + 1;
		bool ownLine = string.IsNullOrWhiteSpace(text[lineStart..closing.Index]);
		int at = ownLine ? lineStart : closing.Index;

		string before = text[..at];
		string separator = ownLine ? string.Empty : newLine;
		if (before.TrimEnd(' ', '\t', '\r', '\n').Length > 0 && !BlankLineEnd().IsMatch(before))
		{
			separator += newLine;
		}

		string items = string.Concat(elements.Select(element => indent + indent + element + newLine));
		string result = before + separator + indent + "<ItemGroup>" + newLine + items + indent + "</ItemGroup>" + newLine + text[at..];
		_ = XDocument.Parse(result);
		return result;
	}

	// Comments and CDATA are matched first, so that a tag inside them does not count.
	[GeneratedRegex(@"<!--.*?-->|<!\[CDATA\[.*?\]\]>|(?<end></Project\s*>)", RegexOptions.Singleline)]
	private static partial Regex RootEnd();

	[GeneratedRegex(@"^([ \t]+)<", RegexOptions.Multiline)]
	private static partial Regex Indentation();

	[GeneratedRegex(@"\n[ \t]*\r?\n\z")]
	private static partial Regex BlankLineEnd();
}

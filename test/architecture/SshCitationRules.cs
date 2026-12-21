// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rule that every C# file of the <c>ssh</c> product names the specification it implements.
/// </summary>
/// <remarks>
/// <para>
/// The statement starts with <c>Specification:</c>. It is either <c>none (GoldBull design)</c>, which only the path of a
/// design page below <c>docs/dev/</c> may follow, or it names its documents:
/// <c>RFC 4253 section 7.1</c>, a draft with its revision and section (<c>draft-ietf-sshm-strict-kex-03 section 2</c>), or
/// another document with its section and a link. It ends with its paragraph or its first sentence.
/// </para>
/// <para>
/// A file with a documented type states it in the <c>&lt;remarks&gt;</c> of one of those types. A file without one (global
/// usings, assembly attributes, a further part of a partial type) may state it in any comment. Every statement of a file
/// is checked, those of members included. The rule reads the form of a statement, not whether it is true.
/// </para>
/// </remarks>
internal static partial class SshCitationRules
{
	private const string RULE = "specification";

	private const string MARKER = "Specification:";

	private const string OWN_DESIGN = "none (GoldBull design)";

	/// <summary>
	/// Finds the faults of a file.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding for a missing statement and one for each incomplete statement.</returns>
	public static IReadOnlyList<SourceViolation> Find(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		SyntaxNode root = file.Tree.GetRoot();
		List<(string Text, int Line)> blocks = [];
		List<(string Text, int Line)> plain = [];
		int plainEnd = -1;

		foreach (SyntaxTrivia trivia in root.DescendantTrivia())
		{
			int line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

			if (trivia.GetStructure() is DocumentationCommentTriviaSyntax documentation)
			{
				blocks.Add((Clean(documentation.ToFullString()), line));
			}
			else if (trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia)
			{
				// Comment lines that follow each other are one block, so a statement may wrap.
				string text = Clean(trivia.ToString());

				if (line == plainEnd + 1)
				{
					plain[^1] = ($"{plain[^1].Text} {text}", plain[^1].Line);
				}
				else
				{
					plain.Add((text, line));
				}

				plainEnd = trivia.GetLocation().GetLineSpan().EndLinePosition.Line + 1;
			}
		}

		blocks.AddRange(plain);

		List<SourceViolation> violations =
		[
			.. blocks.SelectMany(block => Statements(block.Text)
				.Where(static statement => !IsComplete(statement))
				.Select(statement => new SourceViolation(file.RelativePath, LineOfMarker(file, block.Line), RULE, $"'{MARKER} {statement}' is neither '{OWN_DESIGN}' with at most a design page, nor documents with their sections"))),
		];

		List<string> documented =
		[
			.. root.DescendantNodes()
				.Where(static node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
				.SelectMany(static node => node.GetLeadingTrivia())
				.Select(static trivia => trivia.GetStructure())
				.OfType<DocumentationCommentTriviaSyntax>()
				.Select(static documentation => string.Join(' ', documentation.DescendantNodes()
					.OfType<XmlElementSyntax>()
					.Where(static element => element.StartTag.Name.ToString() == "remarks")
					.Select(static element => element.ToString()))),
		];

		bool stated = documented.Count > 0
			? documented.Any(static remarks => remarks.Contains(MARKER, StringComparison.Ordinal))
			: blocks.Any(static block => block.Text.Contains(MARKER, StringComparison.Ordinal));

		if (!stated)
		{
			violations.Add(new SourceViolation(file.RelativePath, 0, RULE, documented.Count > 0
				? $"no documented type has a '{MARKER}' statement in its remarks"
				: $"no comment has a '{MARKER}' statement"));
		}

		return violations;
	}

	/// <summary>
	/// Removes the comment markers and joins the lines.
	/// </summary>
	private static string Clean(string comment) => WhitespacePattern().Replace(CommentMarkerPattern().Replace(comment, string.Empty), " ").Trim();

	/// <summary>
	/// Gets the text of each statement of a comment block.
	/// </summary>
	private static IEnumerable<string> Statements(string block) =>
		block.Split(MARKER).Skip(1).Select(static part => StatementEndPattern().Split(part)[0].Trim().TrimEnd('.', ' '));

	/// <summary>
	/// Gets the line of the first statement at or below the first line of a block.
	/// </summary>
	private static int LineOfMarker(CSharpSourceFile file, int blockLine)
	{
		int start = file.Tree.GetText().Lines[blockLine - 1].Start;
		int marker = file.Text.IndexOf(MARKER, start, StringComparison.Ordinal);

		return marker < 0 ? blockLine : file.LineOf(marker);
	}

	private static bool IsComplete(string statement)
	{
		if (statement.StartsWith(OWN_DESIGN, StringComparison.Ordinal))
		{
			return DesignPagePattern().IsMatch(statement[OWN_DESIGN.Length..]);
		}

		// A link is not read for document names: only other documents carry one.
		string names = LinkPattern().Replace(statement, " ");
		MatchCollection documents = DocumentPattern().Matches(names);

		return documents.Count > 0
			? documents.All(static match => match.Groups["section"].Success
				&& (!match.Groups["draft"].Success || RevisionPattern().IsMatch(match.Groups["draft"].Value)))
			: LinkPattern().IsMatch(statement) && SectionPattern().IsMatch(names);
	}

	// Nothing, or one design page: a citation after "none" would contradict it.
	[GeneratedRegex(@"^(?:[;,]? *(?:see )?(?:<c>)?docs/dev/[A-Za-z0-9_./\-]+\.md(?:</c>)?)?$", RegexOptions.CultureInvariant)]
	private static partial Regex DesignPagePattern();

	[GeneratedRegex(@"^[ \t]*(?:///?|/\*+|\*+/?)|\*+/[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
	private static partial Regex CommentMarkerPattern();

	[GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
	private static partial Regex WhitespacePattern();

	// A paragraph or remarks tag, or the end of a sentence.
	[GeneratedRegex(@"</?(?:para|remarks|list)\b|\.(?=\s+\p{Lu})", RegexOptions.CultureInvariant)]
	private static partial Regex StatementEndPattern();

	[GeneratedRegex(@"\b(?:RFC ?\d+|(?<draft>draft-[A-Za-z0-9\-]*[A-Za-z0-9]))(?<section>,? +(?:sections?|appendix)\b)?", RegexOptions.CultureInvariant)]
	private static partial Regex DocumentPattern();

	[GeneratedRegex(@"-\d{2}$", RegexOptions.CultureInvariant)]
	private static partial Regex RevisionPattern();

	[GeneratedRegex(@"<see\s+href=""[^""]*""\s*/?>|https://[^\s<>""]+", RegexOptions.CultureInvariant)]
	private static partial Regex LinkPattern();

	[GeneratedRegex(@"\b(?:sections?|clause|chapter|appendix)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex SectionPattern();
}

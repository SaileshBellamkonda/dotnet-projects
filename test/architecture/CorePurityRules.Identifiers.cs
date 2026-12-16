// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

internal static partial class CorePurityRules
{
	/// <summary>
	/// Finds the vocabulary words in a text, run by run: the text is cut into runs of letters and digits and a word never spans
	/// two runs. This is the matching of string literals.
	/// </summary>
	/// <param name="text">The value of a string literal, or any other free text.</param>
	/// <returns>The matched words in lower case, in text order; one entry per occurrence, empty when the text is clean.</returns>
	public static IReadOnlyList<string> FindWords(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<string> words = [];

		foreach (ValueMatch run in WordRunRegex().EnumerateMatches(text))
		{
			words.AddRange(MatchSegments(SplitSegments(text.Substring(run.Index, run.Length))));
		}

		return words;
	}

	/// <summary>
	/// Finds the vocabulary words in a declaration identifier: the segments of all its underscore-separated runs form one list,
	/// so that <c>NX_OS_NAME</c> yields <c>nxos</c> exactly as <c>NxOsName</c> does.
	/// </summary>
	/// <param name="identifier">The value text of a declaration identifier.</param>
	/// <returns>The matched words in lower case, in identifier order; one entry per occurrence, empty when the identifier is clean.</returns>
	public static IReadOnlyList<string> FindIdentifierWords(string identifier)
	{
		ArgumentNullException.ThrowIfNull(identifier);

		List<string> segments = [];

		foreach (ValueMatch run in WordRunRegex().EnumerateMatches(identifier))
		{
			segments.AddRange(SplitSegments(identifier.Substring(run.Index, run.Length)));
		}

		return MatchSegments(segments);
	}

	/// <summary>
	/// Finds every vocabulary word in the declaration identifiers and string literals of a file.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One hit per occurrence, in source order; empty when the file is clean.</returns>
	public static IReadOnlyList<PurityHit> FindHits(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		List<(SyntaxToken Token, PurityOrigin Origin)> tokens = [];
		SyntaxNode root = file.Tree.GetRoot();

		foreach (SyntaxNode node in root.DescendantNodes())
		{
			foreach (SyntaxToken token in DeclaredIdentifiers(node))
			{
				if (!token.IsMissing && token.IsKind(SyntaxKind.IdentifierToken))
				{
					tokens.Add((token, PurityOrigin.Declaration));
				}
			}
		}

		foreach (SyntaxToken token in root.DescendantTokens())
		{
			if (IsStringLiteral(token))
			{
				tokens.Add((token, PurityOrigin.Literal));
			}
		}

		List<PurityHit> hits = [];

		foreach ((SyntaxToken token, PurityOrigin origin) in tokens.OrderBy(static pair => pair.Token.SpanStart))
		{
			int line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

			IReadOnlyList<string> words = origin == PurityOrigin.Declaration ? FindIdentifierWords(token.ValueText) : FindWords(token.ValueText);

			foreach (string word in words)
			{
				hits.Add(new PurityHit(line, word, _classes[word], origin));
			}
		}

		return hits;
	}

	/// <summary>
	/// Walks a segment list and collects the vocabulary words: at each position the longest concatenation wins and its segments
	/// are used up.
	/// </summary>
	private static List<string> MatchSegments(List<string> segments)
	{
		List<string> words = [];
		int index = 0;

		while (index < segments.Count)
		{
			int length = MatchAt(segments, index, out string? word);

			if (length > 0)
			{
				words.Add(word!);
				index += length;
			}
			else
			{
				index++;
			}
		}

		return words;
	}

	/// <summary>
	/// Finds the longest run of consecutive segments, starting at an index, whose concatenation is a vocabulary word.
	/// </summary>
	private static int MatchAt(List<string> segments, int index, out string? word)
	{
		int best = 0;
		word = null;
		string joined = string.Empty;

		for (int count = 1; index + count <= segments.Count; count++)
		{
			joined += segments[index + count - 1];

			if (joined.Length > _longestWord)
			{
				break;
			}

			if (_words.TryGetValue(joined, out string? match))
			{
				best = count;
				word = match;
			}
		}

		return best;
	}

	/// <summary>
	/// Splits a run of letters and digits into segments: before an upper-case letter that follows a lower-case one, before the
	/// last capital of an acronym that is followed by a lower-case letter, and at every switch between letters and digits.
	/// </summary>
	private static List<string> SplitSegments(string run)
	{
		List<string> segments = [];
		int start = 0;

		for (int position = 1; position <= run.Length; position++)
		{
			if (position != run.Length && !IsBoundary(run, position))
			{
				continue;
			}

			segments.Add(run[start..position]);
			start = position;
		}

		return segments;
	}

	/// <summary>
	/// Reports whether a segment of a run ends before a position.
	/// </summary>
	private static bool IsBoundary(string run, int position)
	{
		char previous = run[position - 1];
		char current = run[position];

		if (char.IsLower(previous) && char.IsUpper(current))
		{
			return true;
		}

		if (char.IsUpper(previous) && char.IsUpper(current) && position + 1 < run.Length && char.IsLower(run[position + 1]))
		{
			return true;
		}

		return char.IsLetter(previous) != char.IsLetter(current);
	}

	/// <summary>
	/// Reports whether a token is the text of a string literal in any of its forms.
	/// </summary>
	private static bool IsStringLiteral(SyntaxToken token) =>
		token.Kind() is SyntaxKind.StringLiteralToken
			or SyntaxKind.SingleLineRawStringLiteralToken
			or SyntaxKind.MultiLineRawStringLiteralToken
			or SyntaxKind.Utf8StringLiteralToken
			or SyntaxKind.Utf8SingleLineRawStringLiteralToken
			or SyntaxKind.Utf8MultiLineRawStringLiteralToken
			or SyntaxKind.InterpolatedStringTextToken;

	/// <summary>
	/// Gets the identifier tokens that a node declares. A constructor or a finalizer declares nothing: its name repeats the type.
	/// </summary>
	private static IEnumerable<SyntaxToken> DeclaredIdentifiers(SyntaxNode node)
	{
		switch (node)
		{
			case BaseNamespaceDeclarationSyntax declaration:
				foreach (SyntaxToken token in declaration.Name.DescendantTokens())
				{
					yield return token;
				}

				break;
			case BaseTypeDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case DelegateDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case EnumMemberDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case MethodDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case LocalFunctionStatementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case PropertyDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case EventDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case VariableDeclaratorSyntax declaration:
				yield return declaration.Identifier;
				break;
			case ParameterSyntax declaration:
				yield return declaration.Identifier;
				break;
			case TypeParameterSyntax declaration:
				yield return declaration.Identifier;
				break;
			case ForEachStatementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case SingleVariableDesignationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case CatchDeclarationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case FromClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case LetClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case JoinClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case JoinIntoClauseSyntax declaration:
				yield return declaration.Identifier;
				break;
			case QueryContinuationSyntax declaration:
				yield return declaration.Identifier;
				break;
			case TupleElementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case UsingDirectiveSyntax { Alias: { } alias }:
				yield return alias.Name.Identifier;
				break;
			case ExternAliasDirectiveSyntax declaration:
				yield return declaration.Identifier;
				break;
			case LabeledStatementSyntax declaration:
				yield return declaration.Identifier;
				break;
			case AnonymousObjectMemberDeclaratorSyntax { NameEquals: { } nameEquals }:
				yield return nameEquals.Name.Identifier;
				break;
		}
	}

	/// <summary>
	/// Matches a run of letters and digits.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex WordRunRegex();

	/// <summary>
	/// Matches an MSBuild property reference such as <c>$(AssemblyNamePrefix)</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\$\([^)]*\)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex PropertyReferenceRegex();
}

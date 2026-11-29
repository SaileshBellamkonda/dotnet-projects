// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.Architecture;

/// <summary>
/// One C# file, parsed from source text with the Roslyn syntax parser (no compilation, no build output).
/// </summary>
/// <remarks>
/// <para>
/// The scans that look for forbidden <em>calls</em> must not be fooled by prose, so <see cref="Code"/> is the file with
/// every comment, documentation comment and string literal overwritten by spaces. Line breaks and offsets are kept, so a
/// match in <see cref="Code"/> maps to the same line in the original. The scans that read declarations use
/// <see cref="Tree"/> directly.
/// </para>
/// <para>
/// Parsing is tolerant: a file with syntax errors still yields a tree, and code in a region disabled by a preprocessor
/// directive stays in <see cref="Code"/> as plain text, so a violation cannot hide behind <c>#if</c>.
/// </para>
/// </remarks>
internal sealed class CSharpSourceFile
{
	/// <summary>
	/// The parse options shared by every file: the latest language version, with documentation comments parsed as structure.
	/// </summary>
	private static readonly CSharpParseOptions _parseOptions = new(LanguageVersion.Latest, DocumentationMode.Parse, SourceCodeKind.Regular);

	/// <summary>
	/// Initializes a new instance of the <see cref="CSharpSourceFile"/> class.
	/// </summary>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <param name="text">The original text.</param>
	/// <param name="tree">The syntax tree of <paramref name="text"/>.</param>
	/// <param name="code">The text with comments and string literals blanked.</param>
	private CSharpSourceFile(string relativePath, string text, SyntaxTree tree, string code)
	{
		RelativePath = relativePath;
		Text = text;
		Tree = tree;
		Code = code;
	}

	/// <summary>
	/// Gets the repository-relative path of the file.
	/// </summary>
	public string RelativePath { get; }

	/// <summary>
	/// Gets the original text.
	/// </summary>
	public string Text { get; }

	/// <summary>
	/// Gets the syntax tree, parsed with documentation comments as structure.
	/// </summary>
	public SyntaxTree Tree { get; }

	/// <summary>
	/// Gets the text with comments and string literals blanked; it has the same length and line structure as <see cref="Text"/>.
	/// </summary>
	public string Code { get; }

	/// <summary>
	/// Parses a file from text.
	/// </summary>
	/// <param name="relativePath">The repository-relative path, used in findings.</param>
	/// <param name="text">The source text.</param>
	/// <returns>The parsed file.</returns>
	public static CSharpSourceFile Parse(string relativePath, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
		ArgumentNullException.ThrowIfNull(text);

		SyntaxTree tree = CSharpSyntaxTree.ParseText(text, _parseOptions, path: relativePath);
		return new CSharpSourceFile(relativePath, text, tree, Blank(text, tree.GetRoot()));
	}

	/// <summary>
	/// Reads and parses a file from the repository.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <returns>The parsed file; a binary file parses as an empty one.</returns>
	public static CSharpSourceFile Load(string repositoryRoot, string relativePath) =>
		Parse(relativePath, RepositoryFiles.ReadText(repositoryRoot, relativePath) ?? string.Empty);

	/// <summary>
	/// Gets the one-based line of a character offset.
	/// </summary>
	/// <param name="index">The zero-based offset into <see cref="Text"/>.</param>
	/// <returns>The line number.</returns>
	public int LineOf(int index) => Tree.GetText().Lines.GetLineFromPosition(Math.Clamp(index, 0, Math.Max(0, Text.Length - 1))).LineNumber + 1;

	/// <summary>
	/// Gets the one-based line on which a syntax node starts.
	/// </summary>
	/// <param name="node">The node.</param>
	/// <returns>The line number.</returns>
	public static int LineOf(SyntaxNode node)
	{
		ArgumentNullException.ThrowIfNull(node);

		return node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
	}

	/// <summary>
	/// Overwrites every comment, documentation comment and string-like literal of a file with spaces.
	/// </summary>
	/// <param name="text">The original text.</param>
	/// <param name="root">The root of the syntax tree of <paramref name="text"/>.</param>
	/// <returns>A string of the same length and line structure in which only code remains.</returns>
	private static string Blank(string text, SyntaxNode root)
	{
		char[] characters = text.ToCharArray();

		foreach (SyntaxTrivia trivia in root.DescendantTrivia(descendIntoTrivia: false))
		{
			if (trivia.Kind() is SyntaxKind.SingleLineCommentTrivia
				or SyntaxKind.MultiLineCommentTrivia
				or SyntaxKind.SingleLineDocumentationCommentTrivia
				or SyntaxKind.MultiLineDocumentationCommentTrivia)
			{
				Overwrite(characters, trivia.Span.Start, trivia.Span.Length);
			}
		}

		foreach (SyntaxToken token in root.DescendantTokens())
		{
			if (token.Kind() is SyntaxKind.StringLiteralToken
				or SyntaxKind.CharacterLiteralToken
				or SyntaxKind.SingleLineRawStringLiteralToken
				or SyntaxKind.MultiLineRawStringLiteralToken
				or SyntaxKind.Utf8StringLiteralToken
				or SyntaxKind.Utf8SingleLineRawStringLiteralToken
				or SyntaxKind.Utf8MultiLineRawStringLiteralToken
				or SyntaxKind.InterpolatedStringTextToken)
			{
				Overwrite(characters, token.Span.Start, token.Span.Length);
			}
		}

		return new string(characters);
	}

	/// <summary>
	/// Replaces a span of characters with spaces, leaving line breaks in place.
	/// </summary>
	/// <param name="characters">The buffer to change.</param>
	/// <param name="start">The zero-based offset of the first character to replace.</param>
	/// <param name="length">The number of characters to replace; the span is clipped to the buffer.</param>
	private static void Overwrite(char[] characters, int start, int length)
	{
		for (int index = start; index < start + length && index < characters.Length; index++)
		{
			if (characters[index] is not ('\r' or '\n'))
			{
				characters[index] = ' ';
			}
		}
	}
}

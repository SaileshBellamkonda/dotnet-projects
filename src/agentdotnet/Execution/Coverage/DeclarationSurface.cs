// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Hashes what a C# file declares, without the bodies of its members.
/// </summary>
/// <remarks>
/// A change inside a body reaches only the tests that executed the file. A change to anything else, such as a constant, an
/// enum member, an attribute, a base type or a new overload, can reach code that never executed a line of it.
/// </remarks>
internal static partial class DeclarationSurface
{
	/// <summary>
	/// Gets the hash of the declarations of a C# source, or <see langword="null"/> when changes of it cannot be narrowed:
	/// it does not parse, has conditional code, or keeps members out of the coverage report.
	/// </summary>
	public static string? Hash(string source)
	{
		if (Unreported().IsMatch(source))
		{
			return null;
		}

		SyntaxTree tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview));
		SyntaxNode root = tree.GetRoot();
		if (tree.GetDiagnostics().Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
			|| root.DescendantTrivia().Any(static trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia)))
		{
			return null;
		}

		HashSet<SyntaxNode> bodies = [.. root.DescendantNodes().SelectMany(Bodies)];
		StringBuilder surface = new();
		foreach (SyntaxToken token in root.DescendantNodes(node => !bodies.Contains(node), false)
			.Prepend(root)
			.Where(node => !bodies.Contains(node))
			.SelectMany(static node => node.ChildTokens())
			.OrderBy(static token => token.SpanStart))
		{
			surface.Append(token.Text).Append('\n');
		}

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(surface.ToString())));
	}

	/// <summary>
	/// Determines whether a file can keep members that other files declare out of the coverage report: it names such an
	/// attribute for a part of a type, for a whole assembly or module, or under an alias.
	/// </summary>
	public static bool HidesElsewhere(string file, string source)
	{
		if (!Unreported().IsMatch(source))
		{
			return false;
		}

		return Path.GetExtension(file).Equals(".cs", StringComparison.OrdinalIgnoreCase)
			? Spreading().IsMatch(source)
			: source.Contains("AssemblyAttribute", StringComparison.OrdinalIgnoreCase);
	}

	[GeneratedRegex(@"\bpartial\b|\[\s*(assembly|module)\s*:|\busing\s+\w+\s*=", RegexOptions.ExplicitCapture, 1000)]
	private static partial Regex Spreading();

	private static IEnumerable<SyntaxNode> Bodies(SyntaxNode node)
	{
		SyntaxNode?[] bodies = node switch
		{
			BaseMethodDeclarationSyntax method => [method.Body, method.ExpressionBody],
			AccessorDeclarationSyntax accessor => [accessor.Body, accessor.ExpressionBody],
			PropertyDeclarationSyntax property => [property.ExpressionBody],
			IndexerDeclarationSyntax indexer => [indexer.ExpressionBody],
			_ => [],
		};
		return bodies.OfType<SyntaxNode>();
	}

	// The collector leaves members with these attributes out, so a class that executes only them looks unrelated.
	[GeneratedRegex(@"ExcludeFromCodeCoverage|DebuggerHidden|DebuggerNonUserCode|DebuggerStepThrough|GeneratedCode|SecurityCritical|SecuritySafeCritical", RegexOptions.None, 1000)]
	private static partial Regex Unreported();
}

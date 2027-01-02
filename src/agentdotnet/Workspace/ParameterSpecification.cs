// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// One parameter of the wanted list: the name of one that stays, or the declaration of a new one with its value.
/// </summary>
internal sealed record ParameterEntry(string Name, ParameterSyntax? Added, ExpressionSyntax? Value);

/// <summary>
/// Reads the text of a wanted parameter list.
/// </summary>
internal static class ParameterSpecification
{
	/// <summary>
	/// Reads the entries, or says which part is not understood.
	/// </summary>
	public static (IReadOnlyList<ParameterEntry> Entries, string? Refusal) Parse(string text)
	{
		List<ParameterEntry> entries = [];
		foreach (string part in Split(text))
		{
			if (SyntaxFacts.IsValidIdentifier(part.TrimStart('@')))
			{
				entries.Add(new ParameterEntry(part.TrimStart('@'), Added: null, Value: null));
				continue;
			}

			ParameterListSyntax list = SyntaxFactory.ParseParameterList($"({part})");
			if (list.ContainsDiagnostics
				|| list.Parameters is not [{ Type: not null, Default: { } value, AttributeLists.Count: 0, Modifiers.Count: 0 } added]
				|| added.Identifier.ValueText.Length == 0)
			{
				return (entries, $"'{part}' is neither the name of a parameter nor 'Type name = value'.");
			}

			entries.Add(new ParameterEntry(
				added.Identifier.ValueText,
				added.WithDefault(null).WithoutTrivia().WithIdentifier(added.Identifier.WithoutTrivia()),
				value.Value.WithoutTrivia()));
		}

		string? repeated = entries.GroupBy(static entry => entry.Name, StringComparer.Ordinal).FirstOrDefault(static group => group.Count() > 1)?.Key;
		return (entries, repeated is null ? null : $"The parameter '{repeated}' is named twice.");
	}

	// By tokens, so that a comma in a string, a call or a type argument list does not split.
	private static IEnumerable<string> Split(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			yield break;
		}

		int depth = 0;
		int start = 0;
		foreach (SyntaxToken token in SyntaxFactory.ParseTokens(text))
		{
			switch (token.Kind())
			{
				case SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.OpenBraceToken or SyntaxKind.LessThanToken:
					depth++;
					break;
				case SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken or SyntaxKind.CloseBraceToken or SyntaxKind.GreaterThanToken:
					depth--;
					break;
				case SyntaxKind.CommaToken when depth <= 0:
					yield return text[start..token.SpanStart].Trim();
					start = token.Span.End;
					break;
				default:
					break;
			}
		}

		yield return text[start..].Trim();
	}
}

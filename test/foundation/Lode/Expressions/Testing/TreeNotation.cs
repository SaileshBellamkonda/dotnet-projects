// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions.Testing;

/// <summary>
/// Writes the tree that the parser built, with a part in prefix form.
/// </summary>
internal static class TreeNotation
{
	/// <summary>Writes a tree.</summary>
	/// <param name="node">The root.</param>
	/// <returns>The notation.</returns>
	public static string Of(LodeNode node)
		=> node switch
		{
			ReferenceNode reference => reference.Name,
			MemberNode member => $"(. {Of(member.Target)} {member.Name})",
			IndexNode index => $"([] {Of(index.Target)} {Of(index.Index)})",
			CallNode call => Join("(" + call.Name, call.Arguments, ")"),
			UnaryNode unary => $"({unary.Symbol} {Of(unary.Operand)})",
			BinaryNode binary => $"({binary.Symbol} {Of(binary.Left)} {Of(binary.Right)})",
			ConditionalNode choice => $"(? {Of(choice.Condition)} {Of(choice.WhenTrue)} {Of(choice.WhenFalse)})",
			ComprehensionNode loop => $"(for {loop.Variable} {Of(loop.Source)} {(loop.Filter is null ? "-" : Of(loop.Filter))} {Of(loop.Body)})",
			TemplateNode template => Join("(t", template.Parts, ")"),
			SpreadNode spread => "..." + Of(spread.Value),
			LetNode let => $"let {let.Name}={Of(let.Value)}",
			ImportNode import => $"import {import.Reference} as {import.Alias}",
			TypeNode type => Join("type " + type.Name, [.. type.Clauses.Select(static clause => clause.Rule)], string.Empty),
			LodeStandardTag computed => $"@{computed.Name}({Of(computed.Argument)})",
			LodeScope scope => Scope(scope),
			LodeMap map => "{" + string.Join(", ", map.Entries.Select(entry => entry.Key + ": " + Of(entry.Value))) + "}",
			LodeList list => "[" + string.Join(", ", list.Items.Select(Of)) + "]",
			LodeTagged tagged => "@" + tagged.Name + (tagged.Payload is null ? string.Empty : "(" + Of(tagged.Payload) + ")"),
			_ => LodeNotation.Of(node),
		};

	private static string Join(string head, IReadOnlyList<LodeNode> parts, string tail)
	{
		StringBuilder text = new(head);
		foreach (LodeNode part in parts)
		{
			text.Append(' ').Append(Of(part));
		}

		return text.Append(tail).ToString();
	}

	private static string Scope(LodeScope scope)
		=> "scope " + Of(scope.Map) + string.Concat(scope.Declarations.Select(entry => $"; {entry.Keys}: {Of(entry.Entry)}"));
}

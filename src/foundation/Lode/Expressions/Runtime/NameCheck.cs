// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// Checks every name and function of a document before any of it is evaluated.
/// </summary>
/// <remarks>
/// <para>
/// The tree is walked in the order of the document with a list, not with calls.
/// </para>
/// </remarks>
internal static class NameCheck
{
	/// <summary>Finds the first unknown name or function.</summary>
	/// <param name="root">The tree of the document.</param>
	/// <param name="functions">The functions of the program, or <see langword="null"/>.</param>
	/// <param name="document">The document that the tree comes from.</param>
	/// <exception cref="EvaluationException">Thrown at the first one.</exception>
	public static void Run(LodeNode root, LodeHostFunctions? functions, SourceDocument document)
	{
		Stack<(LodeNode Node, Names? Names)> pending = new();
		pending.Push((root, null));
		List<(LodeNode Node, Names? Names)> children = [];
		while (pending.TryPop(out (LodeNode Node, Names? Names) next))
		{
			children.Clear();
			Visit(next.Node, next.Names, functions, document, children);
			for (int index = children.Count - 1; index >= 0; index--)
			{
				pending.Push(children[index]);
			}
		}
	}

	private static void Visit(LodeNode node, Names? names, LodeHostFunctions? functions, SourceDocument document, List<(LodeNode Node, Names? Names)> children)
	{
		void Add(LodeNode? child, Names? scope)
		{
			if (child is not null)
			{
				children.Add((child, scope));
			}
		}

		switch (node)
		{
			case LodeMap map:
				Names mine = Declared(map, null, names);
				foreach ((_, LodeNode value) in map.Entries)
				{
					Add(value, mine);
				}

				break;
			case LodeScope scope:
				VisitScope(scope, names, children);
				break;
			case LodeList list:
				foreach (LodeNode item in list.Items)
				{
					Add(item, names);
				}

				break;
			case LodeTagged tagged:
				Add(tagged.Payload, names);
				break;
			case LodeStandardTag tag:
				Add(tag.Argument, names);
				break;
			case ReferenceNode reference:
				if ((names is { InClause: false } or null) && reference.Name != "$" && names?.Has(reference.Name) != true)
				{
					throw new EvaluationException(document.Report(DiagnosticCodes.GBLD0401, reference.At, reference.Name));
				}

				break;
			case CallNode call:
				CheckFunction(call, names, functions, document);
				foreach (LodeNode argument in call.Arguments)
				{
					Add(argument, names);
				}

				break;
			case ComprehensionNode loop:
				Names inner = new(names, [loop.Variable], names?.InClause == true);
				Add(loop.Source, names);
				Add(loop.Filter, inner);
				Add(loop.Body, inner);
				break;
			case MemberNode member:
				Add(member.Target, names);
				break;
			case IndexNode index:
				Add(index.Target, names);
				Add(index.Index, names);
				break;
			case UnaryNode unary:
				Add(unary.Operand, names);
				break;
			case BinaryNode binary:
				Add(binary.Left, names);
				Add(binary.Right, names);
				break;
			case ConditionalNode choice:
				Add(choice.Condition, names);
				Add(choice.WhenTrue, names);
				Add(choice.WhenFalse, names);
				break;
			case TemplateNode template:
				foreach (LodeNode part in template.Parts)
				{
					Add(part, names);
				}

				break;
			case SpreadNode spread:
				Add(spread.Value, names);
				break;
			case LetNode let:
				Add(let.Value, names);
				break;
			case TypeNode type:
				Names clause = new(names, [], true);
				AddDefaults(type.Type, names, children);
				foreach ((LodeNode where, _, _) in type.Clauses)
				{
					Add(where, clause);
				}

				break;
			default:
				break;
		}
	}

	// A default sees the names of the map that declares its type. The fields are walked with a list, not with calls.
	private static void AddDefaults(TypeSyntax declared, Names? names, List<(LodeNode Node, Names? Names)> children)
	{
		Stack<TypeSyntax> pending = new();
		pending.Push(declared);
		while (pending.TryPop(out TypeSyntax? type))
		{
			foreach (TypeTerm term in type.Alternatives.SelectMany(static alternative => alternative))
			{
				if (term.Item is { } item)
				{
					pending.Push(item);
				}

				if (term.Key is { } key)
				{
					pending.Push(key);
				}

				foreach (FieldSyntax field in term.Fields)
				{
					pending.Push(field.Type);
					if (field.Default is { } value)
					{
						children.Add((value, names));
					}
				}
			}
		}
	}

	private static void VisitScope(LodeScope scope, Names? names, List<(LodeNode Node, Names? Names)> children)
	{
		Names mine = Declared(scope.Map, scope.Declarations, names);
		int next = 0;
		for (int key = 0; key <= scope.Map.Entries.Count; key++)
		{
			while (next < scope.Declarations.Count && scope.Declarations[next].Keys == key)
			{
				children.Add((scope.Declarations[next++].Entry, mine));
			}

			if (key < scope.Map.Entries.Count)
			{
				children.Add((scope.Map.Entries[key].Value, mine));
			}
		}
	}

	private static Names Declared(LodeMap map, IReadOnlyList<(int Keys, LodeDeferred Entry)>? declarations, Names? outer)
	{
		HashSet<string> names = new(map.Entries.Select(static entry => entry.Key), StringComparer.Ordinal);
		foreach ((_, LodeDeferred entry) in declarations ?? [])
		{
			if (entry is LetNode let)
			{
				names.Add(let.Name);
			}
			else if (entry is ImportNode import)
			{
				names.Add(import.Alias);
			}
		}

		return new Names(outer, names, outer?.InClause == true);
	}

	private static void CheckFunction(CallNode call, Names? names, LodeHostFunctions? functions, SourceDocument document)
	{
		if (Evaluator.IsStandardFunction(call.Name))
		{
			return;
		}

		bool host = call.Name.StartsWith("host.", StringComparison.Ordinal);
		if (host && names?.InClause != true && functions?.TryGet(call.Name, out _) == true)
		{
			return;
		}

		throw new EvaluationException(document.Report(host ? DiagnosticCodes.GBLD0405 : DiagnosticCodes.GBLD0404, call.At, call.Name));
	}

	// The names that one map or comprehension declares, and those around it.
	private sealed class Names(Names? outer, HashSet<string> own, bool inClause)
	{
		public bool InClause { get; } = inClause;

		public bool Has(string name)
		{
			for (Names? names = this; names is not null; names = names.Outer)
			{
				if (names.Own.Contains(name))
				{
					return true;
				}
			}

			return false;
		}

		private Names? Outer { get; } = outer;

		private HashSet<string> Own { get; } = own;
	}
}

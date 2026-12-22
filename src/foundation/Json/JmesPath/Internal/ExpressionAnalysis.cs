// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Builds the <see cref="JmesPathAnalysis"/> of a parsed expression.
/// </summary>
internal static class ExpressionAnalysis
{
	/// <summary>
	/// Analyzes a tree whose custom functions are the given ones; every other function is a built-in one.
	/// </summary>
	internal static JmesPathAnalysis Of(SyntaxNode root, IReadOnlyDictionary<string, IJmesPathFunction> custom)
	{
		Walker walker = new(custom);
		bool isConstant = walker.Visit(root, readsDocument: true);
		return new(Array.AsReadOnly([.. walker.Functions]), isConstant, walker.Nodes);
	}

	private sealed class Walker(IReadOnlyDictionary<string, IJmesPathFunction> custom)
	{
		internal SortedSet<string> Functions { get; } = new(StringComparer.Ordinal);

		internal int Nodes { get; private set; }

		// Visits the whole subtree and says whether nothing in it reads the document. The flag says whether the current node
		// is the document here: after a step or a stage, and inside a projection or an &expression, it is a value taken from
		// what came before, which is already accounted for.
		internal bool Visit(SyntaxNode node, bool readsDocument)
		{
			Nodes++;

			// The parser bounds the height of the tree, but this may run on a thread with less stack.
			if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
			{
				throw JmesPathErrors.Limit("The expression is nested too deeply to analyze.");
			}

			// The calls are combined with &=, which evaluates its right side always: every node has to be visited.
			bool constant = true;
			switch (node)
			{
				case CurrentNode or FieldNode or IndexNode:
					return !readsDocument;
				case RootNode:
					return false;
				case VariableNode or LiteralNode or StringNode:
					// A variable reads the document when its binding does, and the let counts that.
					return true;
				case SequenceNode sequence:
					return VisitChain(sequence.Steps, readsDocument);
				case PipeNode pipe:
					return VisitChain(pipe.Stages, readsDocument);
				case ProjectionNode projection:
					constant = !readsDocument;
					if (projection.Condition is not null)
					{
						constant &= Visit(projection.Condition, readsDocument: false);
					}

					constant &= Visit(projection.Each, readsDocument: false);
					return constant;
				case MultiSelectListNode list:
					return VisitAll(list.Items, readsDocument);
				case MultiSelectHashNode hash:
					foreach (HashEntry entry in hash.Entries)
					{
						constant &= Visit(entry.Value, readsDocument);
					}

					return constant;
				case FunctionNode function:
					Functions.Add(function.Function.Name);
					constant = VisitAll(function.Arguments, readsDocument);

					// What a custom function reads is not known.
					return constant && !custom.ContainsKey(function.Function.Name);
				case ExpressionReferenceNode reference:
					return Visit(reference.Expression, readsDocument: false);
				case LetNode let:
					foreach (LetBinding binding in let.Bindings)
					{
						constant &= Visit(binding.Value, readsDocument);
					}

					constant &= Visit(let.Body, readsDocument);
					return constant;
				case NotNode not:
					return Visit(not.Operand, readsDocument);
				case NegateNode negate:
					return Visit(negate.Operand, readsDocument);
				case PlusNode plus:
					return Visit(plus.Operand, readsDocument);
				case ArithmeticNode arithmetic:
					constant = Visit(arithmetic.First, readsDocument);
					foreach (ArithmeticStep step in arithmetic.Steps)
					{
						constant &= Visit(step.Operand, readsDocument);
					}

					return constant;
				case ComparisonNode comparison:
					constant = Visit(comparison.First, readsDocument);
					foreach (ComparisonStep step in comparison.Steps)
					{
						constant &= Visit(step.Operand, readsDocument);
					}

					return constant;
				case AndNode and:
					return VisitAll(and.Operands, readsDocument);
				case OrNode or:
					return VisitAll(or.Operands, readsDocument);
				default:
					throw new InvalidOperationException($"The analysis does not know the node {node.GetType().Name}.");
			}
		}

		private bool VisitAll(IReadOnlyList<SyntaxNode> nodes, bool readsDocument)
		{
			bool constant = true;
			foreach (SyntaxNode node in nodes)
			{
				constant &= Visit(node, readsDocument);
			}

			return constant;
		}

		// The first step reads what the chain reads; each later one reads the result of the one before it.
		private bool VisitChain(IReadOnlyList<SyntaxNode> nodes, bool readsDocument)
		{
			bool constant = Visit(nodes[0], readsDocument);
			for (int index = 1; index < nodes.Count; index++)
			{
				constant &= Visit(nodes[index], readsDocument: false);
			}

			return constant;
		}
	}
}

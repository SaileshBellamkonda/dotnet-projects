// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Writes a parsed expression with every grouping made visible, and parses with the built-in functions.
/// </summary>
internal static class TreeText
{
	/// <summary>
	/// Parses an expression with the built-in functions.
	/// </summary>
	public static SyntaxNode Parse(string expression, JmesPathOptions? options = null)
		=> ExpressionParser.Parse(expression, options ?? new JmesPathOptions(), FunctionSignature.BuiltIns);

	/// <summary>
	/// Parses an expression and writes its tree.
	/// </summary>
	public static string Of(string expression)
		=> Write(Parse(expression));

	private static string Write(SyntaxNode node)
		=> node switch
		{
			CurrentNode => "@",
			RootNode => "$",
			FieldNode field => field.Name,
			VariableNode variable => "$" + variable.Name,
			LiteralNode literal => "`" + literal.Value.GetRawText() + "`",
			StringNode text => "'" + text.Value + "'",
			IndexNode index => string.Create(CultureInfo.InvariantCulture, $"[{index.Index}]"),
			SequenceNode sequence => $"(. {Join(" ", sequence.Steps)})",
			ProjectionNode projection => Projection(projection),
			MultiSelectListNode list => $"[{Join(", ", list.Items)}]",
			MultiSelectHashNode hash => "{" + string.Join(", ", hash.Entries.Select(entry => $"{entry.Key}: {Write(entry.Value)}")) + "}",
			FunctionNode function => $"{function.Function.Name}({Join(", ", function.Arguments)})",
			ExpressionReferenceNode reference => "&" + Write(reference.Expression),
			LetNode let => $"(let {string.Join(", ", let.Bindings.Select(binding => $"${binding.Name}={Write(binding.Value)}"))} in {Write(let.Body)})",
			NotNode not => $"(! {Write(not.Operand)})",
			NegateNode negate => $"(neg {Write(negate.Operand)})",
			PlusNode plus => $"(pos {Write(plus.Operand)})",
			ArithmeticNode arithmetic => $"({Write(arithmetic.First)}{string.Concat(arithmetic.Steps.Select(step => $" {Symbol(step.Operator)} {Write(step.Operand)}"))})",
			ComparisonNode comparison => $"({Write(comparison.First)}{string.Concat(comparison.Steps.Select(step => $" {Symbol(step.Operator)} {Write(step.Operand)}"))})",
			AndNode and => $"({Join(" && ", and.Operands)})",
			OrNode or => $"({Join(" || ", or.Operands)})",
			PipeNode pipe => $"({Join(" | ", pipe.Stages)})",
			_ => throw new ArgumentOutOfRangeException(nameof(node), node, "A node this writer does not know."),
		};

	private static string Join(string separator, IEnumerable<SyntaxNode> nodes)
		=> string.Join(separator, nodes.Select(Write));

	private static string Projection(ProjectionNode projection)
	{
		string each = Write(projection.Each);
		return projection.Kind switch
		{
			ProjectionKind.Elements => $"(list {each})",
			ProjectionKind.Values => $"(values {each})",
			ProjectionKind.Slice => string.Create(
				CultureInfo.InvariantCulture,
				$"(slice {projection.Bounds!.Value.Start}:{projection.Bounds.Value.Stop}:{projection.Bounds.Value.Step} {each})"),
			ProjectionKind.Filter => $"(filter {Write(projection.Condition!)} {each})",
			ProjectionKind.Flatten => $"(flatten {each})",
			_ => throw new ArgumentOutOfRangeException(nameof(projection), projection.Kind, "A projection this writer does not know."),
		};
	}

	private static string Symbol(ArithmeticOperator @operator)
		=> @operator switch
		{
			ArithmeticOperator.Add => "+",
			ArithmeticOperator.Subtract => "-",
			ArithmeticOperator.Multiply => "*",
			ArithmeticOperator.Divide => "/",
			ArithmeticOperator.IntegerDivide => "//",
			ArithmeticOperator.Modulo => "%",
			_ => throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "An operator this writer does not know."),
		};

	private static string Symbol(ComparisonOperator @operator)
		=> @operator switch
		{
			ComparisonOperator.Equal => "==",
			ComparisonOperator.NotEqual => "!=",
			ComparisonOperator.Less => "<",
			ComparisonOperator.LessOrEqual => "<=",
			ComparisonOperator.Greater => ">",
			ComparisonOperator.GreaterOrEqual => ">=",
			_ => throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "An operator this writer does not know."),
		};
}

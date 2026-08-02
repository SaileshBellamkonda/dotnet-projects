// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// A node of a parsed JMESPath expression.
/// </summary>
/// <remarks>
/// <para>
/// A tree is immutable. Only nesting adds depth: a chain of any length is one node that holds its parts in a list.
/// </para>
/// </remarks>
internal abstract record SyntaxNode;

/// <summary><c>@</c>, also where an expression leaves the current node out.</summary>
internal sealed record CurrentNode : SyntaxNode
{
	/// <summary>
	/// Gets the one instance.
	/// </summary>
	/// <value>The node.</value>
	public static CurrentNode Instance { get; } = new();
}

/// <summary><c>$</c>, the document.</summary>
internal sealed record RootNode : SyntaxNode;

/// <summary>A property of the current node.</summary>
/// <param name="Name">The property name.</param>
internal sealed record FieldNode(string Name) : SyntaxNode;

/// <summary>A variable bound by <c>let</c>.</summary>
/// <param name="Name">The name without the dollar sign.</param>
internal sealed record VariableNode(string Name) : SyntaxNode;

/// <summary>A JSON literal.</summary>
/// <param name="Value">The value, which owns its memory.</param>
internal sealed record LiteralNode(JsonElement Value) : SyntaxNode;

/// <summary>A raw string.</summary>
/// <param name="Value">The string.</param>
internal sealed record StringNode(string Value) : SyntaxNode;

/// <summary>An array element, counted from the end when negative.</summary>
/// <param name="Index">The index.</param>
internal sealed record IndexNode(int Index) : SyntaxNode;

/// <summary>
/// Steps joined by dots and brackets: each one reads the result of the one before it.
/// </summary>
/// <param name="Steps">The steps, at least two. A multiselect that is not the first step gives <c>null</c> for <c>null</c>.</param>
internal sealed record SequenceNode(IReadOnlyList<SyntaxNode> Steps) : SyntaxNode;

/// <summary>What a projection takes its items from.</summary>
internal enum ProjectionKind
{
	/// <summary><c>[*]</c>, the elements of an array.</summary>
	Elements = 0,

	/// <summary><c>*</c>, the property values of an object.</summary>
	Values,

	/// <summary><c>[start:stop:step]</c>, a part of an array or of a string.</summary>
	Slice,

	/// <summary><c>[?condition]</c>, the elements of an array that satisfy a condition.</summary>
	Filter,

	/// <summary><c>[]</c>, the elements of an array with nested arrays merged into it.</summary>
	Flatten,
}

/// <summary>The bounds of a slice; a missing one is <see langword="null"/>.</summary>
/// <param name="Start">The first index.</param>
/// <param name="Stop">The index the slice ends before.</param>
/// <param name="Step">The distance between two items.</param>
internal readonly record struct SliceBounds(int? Start, int? Stop, int? Step);

/// <summary>
/// Applies an expression to each item taken from the current node.
/// </summary>
/// <param name="Kind">What the items are.</param>
/// <param name="Each">The expression applied to each item.</param>
/// <param name="Bounds">The bounds of a <see cref="ProjectionKind.Slice"/>.</param>
/// <param name="Condition">The condition of a <see cref="ProjectionKind.Filter"/>.</param>
internal sealed record ProjectionNode(
	ProjectionKind Kind,
	SyntaxNode Each,
	SliceBounds? Bounds = null,
	SyntaxNode? Condition = null) : SyntaxNode;

/// <summary><c>[a, b]</c></summary>
/// <param name="Items">The expressions.</param>
internal sealed record MultiSelectListNode(IReadOnlyList<SyntaxNode> Items) : SyntaxNode;

/// <summary>One entry of a <see cref="MultiSelectHashNode"/>.</summary>
/// <param name="Key">The property name.</param>
/// <param name="Value">The expression of the property value.</param>
internal readonly record struct HashEntry(string Key, SyntaxNode Value);

/// <summary><c>{a: b}</c></summary>
/// <param name="Entries">The entries in source order; of two equal keys the last one wins.</param>
internal sealed record MultiSelectHashNode(IReadOnlyList<HashEntry> Entries) : SyntaxNode;

/// <summary>A function call.</summary>
/// <param name="Function">The function, which accepts this number of arguments.</param>
/// <param name="Arguments">The arguments.</param>
internal sealed record FunctionNode(FunctionSignature Function, IReadOnlyList<SyntaxNode> Arguments) : SyntaxNode;

/// <summary><c>&amp;expression</c>, only as a function argument.</summary>
/// <param name="Expression">The expression the function runs.</param>
internal sealed record ExpressionReferenceNode(SyntaxNode Expression) : SyntaxNode;

/// <summary>One variable of a <see cref="LetNode"/>.</summary>
/// <param name="Name">The name without the dollar sign.</param>
/// <param name="Value">The expression, evaluated outside the <c>let</c>.</param>
internal readonly record struct LetBinding(string Name, SyntaxNode Value);

/// <summary><c>let $a = b in c</c></summary>
/// <param name="Bindings">The variables.</param>
/// <param name="Body">The expression that reads them.</param>
internal sealed record LetNode(IReadOnlyList<LetBinding> Bindings, SyntaxNode Body) : SyntaxNode;

/// <summary><c>!a</c></summary>
/// <param name="Operand">The negated expression.</param>
internal sealed record NotNode(SyntaxNode Operand) : SyntaxNode;

/// <summary><c>-a</c></summary>
/// <param name="Operand">The negated expression.</param>
internal sealed record NegateNode(SyntaxNode Operand) : SyntaxNode;

/// <summary><c>+a</c>, which gives <c>null</c> for anything that is no number.</summary>
/// <param name="Operand">The expression.</param>
internal sealed record PlusNode(SyntaxNode Operand) : SyntaxNode;

/// <summary>An arithmetic operator.</summary>
internal enum ArithmeticOperator
{
	/// <summary><c>+</c></summary>
	Add = 0,

	/// <summary><c>-</c></summary>
	Subtract,

	/// <summary><c>*</c></summary>
	Multiply,

	/// <summary><c>/</c></summary>
	Divide,

	/// <summary><c>//</c></summary>
	IntegerDivide,

	/// <summary><c>%</c></summary>
	Modulo,
}

/// <summary>One operator and its right operand in an <see cref="ArithmeticNode"/>.</summary>
/// <param name="Operator">The operator.</param>
/// <param name="Operand">The right operand.</param>
internal readonly record struct ArithmeticStep(ArithmeticOperator Operator, SyntaxNode Operand);

/// <summary>Operators of one precedence, applied from the left.</summary>
/// <param name="First">The leftmost operand.</param>
/// <param name="Steps">The operators in source order.</param>
internal sealed record ArithmeticNode(SyntaxNode First, IReadOnlyList<ArithmeticStep> Steps) : SyntaxNode;

/// <summary>A comparison operator.</summary>
internal enum ComparisonOperator
{
	/// <summary><c>==</c></summary>
	Equal = 0,

	/// <summary><c>!=</c></summary>
	NotEqual,

	/// <summary><c>&lt;</c></summary>
	Less,

	/// <summary><c>&lt;=</c></summary>
	LessOrEqual,

	/// <summary><c>&gt;</c></summary>
	Greater,

	/// <summary><c>&gt;=</c></summary>
	GreaterOrEqual,
}

/// <summary>One operator and its right operand in a <see cref="ComparisonNode"/>.</summary>
/// <param name="Operator">The operator.</param>
/// <param name="Operand">The right operand.</param>
internal readonly record struct ComparisonStep(ComparisonOperator Operator, SyntaxNode Operand);

/// <summary>Comparisons, applied from the left.</summary>
/// <param name="First">The leftmost operand.</param>
/// <param name="Steps">The comparisons in source order.</param>
internal sealed record ComparisonNode(SyntaxNode First, IReadOnlyList<ComparisonStep> Steps) : SyntaxNode;

/// <summary><c>a &amp;&amp; b</c></summary>
/// <param name="Operands">The operands, at least two.</param>
internal sealed record AndNode(IReadOnlyList<SyntaxNode> Operands) : SyntaxNode;

/// <summary><c>a || b</c></summary>
/// <param name="Operands">The operands, at least two.</param>
internal sealed record OrNode(IReadOnlyList<SyntaxNode> Operands) : SyntaxNode;

/// <summary><c>a | b</c>: unlike a step of a sequence, a stage also runs on <c>null</c>.</summary>
/// <param name="Stages">The stages, at least two.</param>
internal sealed record PipeNode(IReadOnlyList<SyntaxNode> Stages) : SyntaxNode;

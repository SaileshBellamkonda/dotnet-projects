// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// What a parsed JMESPath expression uses, found without evaluating it.
/// </summary>
/// <remarks>
/// <para>An analysis is immutable and thread-safe.</para>
/// </remarks>
public sealed class JmesPathAnalysis
{
	internal JmesPathAnalysis(IReadOnlyList<string> functions, bool isConstant, int nodeCount)
	{
		Functions = functions;
		IsConstant = isConstant;
		NodeCount = nodeCount;
	}

	/// <summary>
	/// Gets the functions the expression calls, built-in and custom.
	/// </summary>
	/// <value>Each name once, in ordinal order.</value>
	public IReadOnlyList<string> Functions { get; }

	/// <summary>
	/// Gets a value indicating whether the expression does not read the document.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when no part of the expression reads the document, so evaluating it gives the same result for
	/// every document. A call of a custom function counts as reading it. Evaluation can still fail on a document that the
	/// limits or the JSON model refuse.
	/// </value>
	/// <remarks>
	/// <para>
	/// The answer is conservative: <see langword="false"/> does not mean that the result has to vary. <c>a | `1`</c> reads
	/// the document, so it is not constant, although its result is always 1.
	/// </para>
	/// </remarks>
	public bool IsConstant { get; }

	/// <summary>
	/// Gets the number of syntax nodes of the expression.
	/// </summary>
	/// <value>The size of the parsed expression, not the work of evaluating it.</value>
	/// <remarks>
	/// <para>
	/// Every node of the parsed tree counts one. That includes the current node (<c>@</c>) the parser supplies where a path
	/// starts with a bracket or a wildcard, and where a projection applies nothing further. The operands of one chain of an
	/// operator, such as <c>a || b || c</c>, share one node, as do the steps of one path. Parentheses, the keys of a
	/// multiselect hash, variable names of a <c>let</c> and the bounds of a slice are not nodes.
	/// </para>
	/// </remarks>
	public int NodeCount { get; }
}

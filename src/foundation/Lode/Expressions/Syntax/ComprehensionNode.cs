// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A list that is built from a list.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="variable">The name of the element.</param>
/// <param name="source">The list that is walked.</param>
/// <param name="filter">The filter.</param>
/// <param name="body">The value for each element.</param>
internal sealed class ComprehensionNode(TextPosition at, string variable, LodeNode source, LodeNode? filter, LodeNode body) : LodeDeferred(at, Heights.Above(source, filter, body))
{
	/// <summary>Gets the name of the element.</summary>
	/// <value>The name after <c>for</c>.</value>
	public string Variable { get; } = variable;

	/// <summary>Gets the list that is walked.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Source { get; } = source;

	/// <summary>Gets the filter.</summary>
	/// <value><see langword="null"/> without <c>if</c>.</value>
	public LodeNode? Filter { get; } = filter;

	/// <summary>Gets the value for each element.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Body { get; } = body;
}

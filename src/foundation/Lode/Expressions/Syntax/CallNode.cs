// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A call of a function.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="name">The name of the function.</param>
/// <param name="arguments">The arguments.</param>
internal sealed class CallNode(TextPosition at, string name, IReadOnlyList<LodeNode> arguments) : LodeDeferred(at, Heights.Above(arguments))
{
	/// <summary>Gets the name of the function.</summary>
	/// <value>A dotted name for a host function.</value>
	public string Name { get; } = name;

	/// <summary>Gets the arguments.</summary>
	/// <value>In order.</value>
	public IReadOnlyList<LodeNode> Arguments { get; } = arguments;
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Reads the constructs of the full profile for the parser, which reads the data around them.
/// </summary>
/// <remarks>
/// <para>
/// Each method starts at the first token of its construct. It opens frames instead of calling itself, so that nesting
/// uses no call stack.
/// </para>
/// </remarks>
internal abstract class FullProfileSyntax
{
	/// <summary>Takes a part of the tree that needs evaluation and checks how deep its evaluation nests.</summary>
	/// <param name="parser">The parser.</param>
	/// <param name="part">The part.</param>
	/// <returns><see langword="false"/> when it nests too deep, which is reported.</returns>
	public abstract bool Accept(ref Parser parser, LodeDeferred part);

	/// <summary>Reads a <c>let</c>, <c>type</c> or <c>import</c> entry, after its keyword.</summary>
	/// <param name="parser">The parser.</param>
	/// <param name="keyword">The keyword.</param>
	/// <param name="start">Where the entry starts.</param>
	public abstract void ReadDeclaration(ref Parser parser, string keyword, TextPosition start);

	/// <summary>Reads a spread of a map or list, from its dots.</summary>
	/// <param name="parser">The parser.</param>
	/// <param name="depth">The level of what the map or list holds.</param>
	public abstract void ReadSpread(ref Parser parser, int depth);

	/// <summary>Reads an interpolated string, a parenthesized expression or a reference in place of a value.</summary>
	/// <param name="parser">The parser.</param>
	public abstract void ReadValue(ref Parser parser);

	/// <summary>Reads the payload of a tag, which is an expression.</summary>
	/// <param name="parser">The parser, whose value depth is that of the payload.</param>
	public abstract void ReadPayload(ref Parser parser);
}

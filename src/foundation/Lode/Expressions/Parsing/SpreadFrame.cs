// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Parsing;

/// <summary>
/// A spread of a parenthesized expression.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="at">Where the dots stand.</param>
internal sealed class SpreadFrame(DocumentParser document, TextPosition at) : SyntaxFrame
{
	private bool _asked;

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (!_asked)
		{
			_asked = true;
			parser.Push(new GroupFrame(document, new OperatorCount()) { Depth = Depth });
			return;
		}

		SpreadNode spread = new(at, parser.Value);
		if (document.Accept(ref parser, spread))
		{
			parser.Return(spread);
		}
	}
}

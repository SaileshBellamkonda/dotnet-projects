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
/// The value of a <c>let</c> entry.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="name">The declared name.</param>
/// <param name="at">Where the entry starts.</param>
internal sealed class LetFrame(DocumentParser document, string name, TextPosition at) : SyntaxFrame
{
	private bool _asked;

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (!_asked)
		{
			_asked = true;
			parser.ReadValueAt(Depth);
			return;
		}

		LetNode entry = new(at, name, parser.Value);
		if (document.Accept(ref parser, entry))
		{
			parser.Return(entry);
		}
	}
}

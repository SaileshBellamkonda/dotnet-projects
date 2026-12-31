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
/// An interpolated string.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="operators">The count of the outermost expression.</param>
internal sealed class TemplateFrame(DocumentParser document, OperatorCount operators) : SyntaxFrame
{
	private readonly List<LodeNode> _parts = [];
	private TextPosition _at;
	private int _bytes;
	private bool _interpolated;

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (!_interpolated)
		{
			_at = parser.Token.Start;
		}
		else
		{
			_parts.Add(parser.Value);

			// The closing brace is not taken: the text goes on right after it.
			if (parser.Token.Kind != TokenKind.RightBrace)
			{
				parser.Expected("'}'");
				return;
			}
		}

		if (!parser.ReadTemplatePart(_at, ref _bytes, out string text, out bool interpolation))
		{
			return;
		}

		if (text.Length > 0)
		{
			_parts.Add(new LodeString(text));
		}

		if (interpolation)
		{
			if (parser.CheckDepth(Depth, _at))
			{
				_interpolated = true;
				parser.Advance();
				parser.Push(new ExpressionParser(document, operators) { Depth = Depth + 1 });
			}

			return;
		}

		parser.Advance();
		Finish(ref parser);
	}

	private void Finish(ref Parser parser)
	{
		if (!_interpolated)
		{
			parser.Return(_parts.Count == 0 ? new LodeString(string.Empty) : _parts[0]);
			return;
		}

		TemplateNode template = new(_at, _parts);
		if (document.Accept(ref parser, template))
		{
			parser.Return(template);
		}
	}
}

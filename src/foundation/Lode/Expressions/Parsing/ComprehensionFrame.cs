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
/// A comprehension, from its bracket.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="operators">The count of the outermost expression.</param>
internal sealed class ComprehensionFrame(DocumentParser document, OperatorCount operators) : SyntaxFrame
{
	private TextPosition _at;
	private string _variable = string.Empty;
	private LodeNode _source = new LodeNull();
	private LodeNode? _filter;
	private State _state;

	private enum State
	{
		Start,
		Source,
		Filter,
		Body,
	}

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		switch (_state)
		{
			case State.Start:
				ReadHead(ref parser);
				break;
			case State.Source:
				_source = parser.Value;
				if (parser.Token.Kind == TokenKind.Identifier && parser.Raw(parser.Token).SequenceEqual("if"u8))
				{
					parser.Advance();
					Nest(ref parser, State.Filter);
				}
				else
				{
					ReadBody(ref parser);
				}

				break;
			case State.Filter:
				_filter = parser.Value;
				ReadBody(ref parser);
				break;
			default:
				Close(ref parser);
				break;
		}
	}

	private void Nest(ref Parser parser, State state)
	{
		_state = state;
		parser.Push(new ExpressionParser(document, operators) { Depth = Depth });
	}

	// The current token is the bracket, and the word for follows it.
	private void ReadHead(ref Parser parser)
	{
		_at = parser.Token.Start;
		parser.Advance();
		parser.Advance();
		Token variable = parser.Token;
		if (variable.Kind != TokenKind.Identifier || !variable.SpaceBefore)
		{
			parser.Expected("a name");
			return;
		}

		if (!parser.CheckName(variable.ByteLength, variable.Start))
		{
			return;
		}

		_variable = parser.Text(variable);
		parser.Advance();
		if (parser.Token.Kind != TokenKind.Identifier || !parser.Raw(parser.Token).SequenceEqual("in"u8))
		{
			parser.Expected("'in'");
			return;
		}

		parser.Advance();
		Nest(ref parser, State.Source);
	}

	private void ReadBody(ref Parser parser)
	{
		if (parser.Token.Kind != TokenKind.Colon)
		{
			parser.Expected("':'");
			return;
		}

		parser.Advance();
		Nest(ref parser, State.Body);
	}

	private void Close(ref Parser parser)
	{
		if (parser.Token.Kind != TokenKind.RightBracket)
		{
			parser.Expected("']'");
			return;
		}

		ComprehensionNode comprehension = new(_at, _variable, _source, _filter, parser.Value);
		parser.Advance();
		if (document.Accept(ref parser, comprehension))
		{
			parser.Return(comprehension);
		}
	}
}

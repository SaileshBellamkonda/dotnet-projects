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
/// The type and the <c>where</c> clauses of a <c>type</c> entry.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="name">The declared name.</param>
/// <param name="at">Where the entry starts.</param>
internal sealed class TypeDeclarationFrame(DocumentParser document, string name, TextPosition at) : SyntaxFrame
{
	private readonly List<LodeNode> _clauses = [];
	private State _state;

	private enum State
	{
		Start,
		Type,
		Clause,
	}

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (_state == State.Start)
		{
			_state = State.Type;
			parser.Push(new TypeFrame(document, new OperatorCount()) { Depth = Depth });
			return;
		}

		if (_state == State.Clause)
		{
			_clauses.Add(parser.Value);
		}

		if (parser.Token.Kind == TokenKind.Identifier && parser.Raw(parser.Token).SequenceEqual("where"u8)
			&& parser.Peek().Kind == TokenKind.LeftParenthesis)
		{
			_state = State.Clause;
			parser.Advance();
			parser.Push(new GroupFrame(document, new OperatorCount()) { Depth = Depth });
			return;
		}

		TypeNode entry = new(at, name, _clauses);
		if (document.Accept(ref parser, entry))
		{
			parser.Return(entry);
		}
	}
}

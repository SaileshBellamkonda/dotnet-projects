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
/// <param name="nameAt">Where the name stands.</param>
internal sealed class TypeDeclarationFrame(DocumentParser document, string name, TextPosition at, TextPosition nameAt) : SyntaxFrame
{
	private readonly List<(LodeNode Rule, string Text, TextPosition At)> _clauses = [];
	private TypeFrame? _type;
	private TextPosition _open;
	private GroupFrame? _group;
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
			_type = new TypeFrame(document, new OperatorCount()) { Depth = Depth };
			parser.Push(_type);
			return;
		}

		if (_state == State.Clause)
		{
			// The state is set together with the group.
			_clauses.Add((parser.Value, parser.Between(_open.Offset, _group!.End), _open));
		}

		if (parser.Token.Kind == TokenKind.Identifier && parser.Raw(parser.Token).SequenceEqual("where"u8)
			&& parser.Peek().Kind == TokenKind.LeftParenthesis)
		{
			_state = State.Clause;
			parser.Advance();
			_open = parser.Token.Start;
			_group = new GroupFrame(document, new OperatorCount()) { Depth = Depth };
			parser.Push(_group);
			return;
		}

		// The first run pushed the type frame.
		TypeNode entry = new(at, name, _type!.Syntax, _clauses) { NameAt = nameAt };
		if (document.Accept(ref parser, entry))
		{
			parser.Return(entry);
		}
	}
}

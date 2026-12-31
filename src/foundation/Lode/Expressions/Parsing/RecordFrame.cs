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
/// A record type and its fields.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="operators">The count of the outermost type.</param>
internal sealed class RecordFrame(DocumentParser document, OperatorCount operators) : SyntaxFrame
{
	private readonly HashSet<string> _fields = new(StringComparer.Ordinal);
	private State _state;
	private readonly List<FieldSyntax> _declared = [];
	private TypeFrame? _field;
	private string _name = string.Empty;
	private bool _optional;

	private enum State
	{
		Start,
		Type,
		Default,
	}

	/// <summary>Gets the highest nesting of the types of the fields.</summary>
	/// <value>0 without a field.</value>
	public int Height { get; private set; }

	/// <summary>Gets the fields.</summary>
	/// <value>In the order of their declaration.</value>
	public IReadOnlyList<FieldSyntax> Fields => _declared;

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (_state == State.Type && _field is not null)
		{
			Height = Math.Max(Height, _field.Height);
			_declared.Add(new FieldSyntax(_name, _optional, _field.Syntax));
		}
		else if (_state == State.Default)
		{
			_declared[^1].Default = parser.Value;
		}

		if (_state == State.Start)
		{
			if (!parser.CheckDepth(Depth, parser.Token.Start))
			{
				return;
			}

			parser.Advance();
			ReadField(ref parser);
			return;
		}

		if (_state == State.Type && parser.IsOperator("="u8) && !parser.Token.LineBreakBefore)
		{
			_state = State.Default;
			parser.Advance();
			_declared[^1].DefaultAt = parser.Token.Start;
			parser.ReadValueAt(Depth + 1);
			return;
		}

		if (parser.Token.Kind == TokenKind.Semicolon)
		{
			parser.Advance();
		}
		else if (parser.Token.Kind != TokenKind.RightBrace && !parser.Token.LineBreakBefore)
		{
			parser.Expected("';' or '}'");
			return;
		}

		ReadField(ref parser);
	}

	// Ends the record, or reads a key up to its type.
	private void ReadField(ref Parser parser)
	{
		Token key = parser.Token;
		if (key.Kind == TokenKind.RightBrace)
		{
			parser.Advance();
			parser.Return(new LodeNull());
			return;
		}

		if (key.Kind is not (TokenKind.Identifier or TokenKind.QuotedString))
		{
			parser.Expected("a field or '}'");
			return;
		}

		if (!parser.CheckName(key.ByteLength, key.Start))
		{
			return;
		}

		string name = parser.Text(key);
		if (!_fields.Add(name))
		{
			parser.Fail(DiagnosticCodes.GBLD0414, key.Start, name);
			return;
		}

		_name = name;
		parser.Advance();
		_optional = parser.IsOperator("?"u8) && !parser.Token.SpaceBefore;
		if (_optional)
		{
			parser.Advance();
		}

		if (parser.Token.Kind != TokenKind.Colon)
		{
			parser.Expected("':'");
			return;
		}

		parser.Advance();
		_state = State.Type;
		_field = new TypeFrame(document, operators) { Depth = Depth + 1 };
		parser.Push(_field);
	}
}

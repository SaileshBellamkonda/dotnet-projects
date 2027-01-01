// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <content>Values and tags.</content>
internal ref partial struct Parser
{
	private void ReadValue()
	{
		switch (_token.Kind)
		{
			case TokenKind.LeftBrace:
				if (CheckDepth(_valueDepth, _token.Start))
				{
					OpenMap(_valueDepth);
				}

				break;
			case TokenKind.LeftBracket:
				if (CheckDepth(_valueDepth, _token.Start))
				{
					Open(new ListFrame { Depth = _valueDepth, Closer = TokenKind.RightBracket });
				}

				break;
			case TokenKind.At:
				ReadTag();
				break;
			case TokenKind.Identifier:
				ReadWordValue();
				break;
			case TokenKind.QuotedString or TokenKind.RawString or TokenKind.MultilineString:
				// Counted before the string is made.
				if (CountNode(_token.Start))
				{
					Take(new LodeString(_lexer.GetText(_token)));
				}

				break;
			case TokenKind.Integer:
				Scalar(new LodeInteger(_token.Literal<BigInteger>()));
				break;
			case TokenKind.Number:
				Scalar(new LodeNumber(_token.Literal<string>()));
				break;
			case TokenKind.Duration:
				Scalar(new LodeDuration(_token.Literal<TimeSpan>()));
				break;
			case TokenKind.Date:
				Scalar(new LodeDate(_token.Literal<DateOnly>()));
				break;
			case TokenKind.Time:
				Scalar(new LodeTime(_token.Literal<TimeOnly>()));
				break;
			case TokenKind.Timestamp:
				Scalar(new LodeTimestamp(_token.Literal<DateTimeOffset>()));
				break;
			case TokenKind.Bytes:
				Scalar(new LodeBytes(_token.Literal<byte[]>()));
				break;
			case TokenKind.TemplateString:
				ReadFullValue("an interpolated string");
				break;
			case TokenKind.LeftParenthesis:
				ReadFullValue("an expression");
				break;
			default:
				if (IsOperator("$"u8))
				{
					ReadFullValue("a reference");
				}
				else
				{
					Expected("a value");
				}

				break;
		}
	}

	// null, true and false; any other word, also one that starts with one of them, is a reference.
	private void ReadWordValue()
	{
		ReadOnlySpan<byte> word = _lexer.Raw(_token);
		if (word.SequenceEqual("null"u8))
		{
			Scalar(new LodeNull());
		}
		else if (word.SequenceEqual("true"u8) || word.SequenceEqual("false"u8))
		{
			Scalar(new LodeBoolean(word[0] == 't'));
		}
		else
		{
			ReadFullValue("a reference");
		}
	}

	private void ReadFullValue(string construct)
	{
		if (ReadsFullSyntax(out FullProfileSyntax? syntax))
		{
			syntax.ReadValue(ref this);
		}
		else
		{
			Refuse(construct, _token.Start);
		}
	}

	// The current token is the whole value.
	private void Scalar(LodeNode value)
	{
		if (CountNode(_token.Start))
		{
			Take(value);
		}
	}

	// The current token is the whole value, which is counted.
	private void Take(LodeNode value)
	{
		_value = value;
		Positions?.Values.Add(value, _token.Start);
		Advance();
		_step = Step.Completed;
	}

	private void ReadTag()
	{
		TextPosition start = _token.Start;
		if (!ReadTagName(start, out string name))
		{
			return;
		}

		bool standard = StandardTags.IsStandard(name);
		if (!standard && _options.RejectUnknownTags)
		{
			Fail(DiagnosticCodes.GBLD0305, start, name);
			return;
		}

		bool payload = _token.Kind == TokenKind.LeftParenthesis && !_token.SpaceBefore;
		if (payload)
		{
			if (!CheckDepth(_valueDepth + 1, _token.Start))
			{
				return;
			}

			Advance();
		}

		if (!payload || _token.Kind == TokenKind.RightParenthesis)
		{
			if (standard)
			{
				Fail(DiagnosticCodes.GBLD0303, start, name);
			}
			else if (CountNode(start))
			{
				_value = new LodeTagged(name, null);
				TagPositions?.Add(_value, start);
				Positions?.Values.Add(_value, start);
				if (payload)
				{
					Advance();
				}

				_step = Step.Completed;
			}
		}
		else if (standard && IsString(_token.Kind) && (!ReadsFullSyntax(out _) || Peek().Kind == TokenKind.RightParenthesis))
		{
			ReadStandardArgument(name, start);
		}
		else if (standard || CountNode(start))
		{
			_frames.Add(new TagFrame { Depth = _valueDepth + 1, Name = name, Start = start });
			_valueDepth++;
			if (ReadsFullSyntax(out FullProfileSyntax? syntax))
			{
				syntax.ReadPayload(ref this);
			}
			else
			{
				_step = Step.Value;
			}
		}
	}

	// The name is identifiers joined by dots, all glued to the @.
	private bool ReadTagName(TextPosition start, out string name)
	{
		name = string.Empty;
		StringBuilder? joined = null;
		int length = 0;
		bool more = true;
		while (more)
		{
			Advance();
			if (_token.Kind != TokenKind.Identifier || _token.SpaceBefore)
			{
				return Expected("a tag name");
			}

			length += _token.ByteLength;
			if (!CheckName(length, start))
			{
				return false;
			}

			// Only a name with a dot is built up; most names are their first part.
			string part = _lexer.GetText(_token);
			if (joined is null)
			{
				name = part;
			}
			else
			{
				joined.Append(part);
			}

			Advance();
			more = _token.Kind == TokenKind.Dot && !_token.SpaceBefore;
			if (more)
			{
				joined ??= new StringBuilder(name);
				joined.Append('.');
				length++;
			}
		}

		name = joined?.ToString() ?? name;
		return true;
	}

	// A standard tag takes one string, whose length is checked before the string is made.
	private void ReadStandardArgument(string tag, TextPosition start)
	{
		if ((tag is "decimal" or "duration") && _token.ByteLength > _limits.MaxNumberChars)
		{
			Fail(DiagnosticCodes.GBLD0015, _token.Start, DiagnosticFactory.Text(_limits.MaxNumberChars));
			return;
		}

		if (!CountNode(start))
		{
			return;
		}

		if (!StandardTags.TryCreate(tag, _lexer.GetText(_token), out LodeNode? value))
		{
			Fail(DiagnosticCodes.GBLD0304, _token.Start, tag);
			return;
		}

		Advance();
		if (ExpectEndOfPayload())
		{
			_value = value;
			Positions?.Values.Add(value, start);
			Advance();
			_step = Step.Completed;
		}
	}

	private bool ExpectEndOfPayload()
		=> _token.Kind switch
		{
			TokenKind.RightParenthesis => true,
			TokenKind.Comma => Fail(DiagnosticCodes.GBLD0207, _token.Start),
			_ => Expected("')'"),
		};

	// The payload of a tag is complete.
	private void CompleteTag(TagFrame frame)
	{
		if (!ExpectEndOfPayload())
		{
			return;
		}

		_frames.RemoveAt(_frames.Count - 1);
		if (StandardTags.IsStandard(frame.Name))
		{
			// Only a payload that is not a string literal gets here: in a full document it may compute the string.
			if (_value is not LodeDeferred argument || !ReadsFullSyntax(out FullProfileSyntax? syntax))
			{
				Fail(DiagnosticCodes.GBLD0303, frame.Start, frame.Name);
				return;
			}

			LodeStandardTag computed = new(frame.Start, frame.Name, argument);
			if (!syntax.Accept(ref this, computed))
			{
				return;
			}

			_value = computed;
		}
		else
		{
			_value = new LodeTagged(frame.Name, _value);
		}

		TagPositions?.Add(_value, frame.Start);
		Positions?.Values.Add(_value, frame.Start);
		Advance();
		_step = Step.Completed;
	}
}

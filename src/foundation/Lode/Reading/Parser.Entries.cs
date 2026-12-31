// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Reading;

/// <content>Entries, key paths, merging and separators.</content>
internal ref partial struct Parser
{
	private void ReadEntry()
	{
		bool removed = _token.Kind == TokenKind.Removal;
		if (removed)
		{
			Advance();
		}

		// The loop reads an entry only inside a map.
		MapFrame frame = (MapFrame)_frames[^1];
		frame.Discard = removed;
		if (IsOperator("..."u8))
		{
			if (ReadsFullSyntax(out FullProfileSyntax? spread))
			{
				spread.ReadSpread(ref this, frame.Depth + 1);
			}
			else
			{
				Refuse("a spread", _token.Start);
			}

			return;
		}

		TextPosition start = _token.Start;
		bool quoted = _token.Kind != TokenKind.Identifier;
		List<(string Name, TextPosition At)> path = [];
		Token last = _token;
		if (!ReadSegment(path, "a key"))
		{
			return;
		}

		if (!quoted && (path[0].Name is "let" or "type") && _token.Kind == TokenKind.Identifier)
		{
			if (ReadsFullSyntax(out FullProfileSyntax? declaration))
			{
				declaration.ReadDeclaration(ref this, path[0].Name, start);
			}
			else
			{
				Refuse(path[0].Name, start);
			}

			return;
		}

		if (!quoted && path[0].Name == "import" && _token.Kind == TokenKind.QuotedString && IsImport())
		{
			if (ReadsFullSyntax(out FullProfileSyntax? import))
			{
				import.ReadDeclaration(ref this, path[0].Name, start);
			}
			else
			{
				Refuse(path[0].Name, start);
			}

			return;
		}

		while (_token.Kind == TokenKind.Dot)
		{
			if (_token.SpaceBefore)
			{
				Fail(DiagnosticCodes.GBLD0205, _lexer.After(last));
				return;
			}

			if (!CheckDepth(frame.Depth + path.Count, path[^1].At))
			{
				return;
			}

			Token dot = _token;
			Advance();
			if (_token.SpaceBefore && _token.Kind != TokenKind.EndOfInput)
			{
				Fail(DiagnosticCodes.GBLD0205, _lexer.After(dot));
				return;
			}

			last = _token;
			quoted |= _token.Kind != TokenKind.Identifier;
			if (!ReadSegment(path, "a key"))
			{
				return;
			}
		}

		if (!quoted && !removed && IsRootReference(frame, path, start))
		{
			ReadRootAsValue();
			return;
		}

		int keys = path.Count;
		while (IsString(_token.Kind))
		{
			if (!_token.SpaceBefore)
			{
				Expected("':' or '{'");
				return;
			}

			if (!CheckDepth(frame.Depth + path.Count, path[^1].At) || !ReadSegment(path, "a label"))
			{
				return;
			}
		}

		int depth = frame.Depth + path.Count;
		if (_token.Kind == TokenKind.Colon && keys == path.Count)
		{
			if (Reserve(frame, path, removed, start))
			{
				Advance();
				_valueDepth = depth;
				_step = Step.Value;
			}
		}
		else if (_token.Kind == TokenKind.LeftBrace)
		{
			if (CheckDepth(depth, _token.Start) && Reserve(frame, path, removed, start))
			{
				OpenMap(depth);
			}
		}
		else
		{
			Expected(keys == path.Count ? "':' or '{'" : "'{'");
		}
	}

	// A dotted path that no ':' or '{' can follow, as the first thing in the document, is a reference.
	private readonly bool IsRootReference(MapFrame frame, List<(string Name, TextPosition At)> path, TextPosition start)
		=> frame.Closer == TokenKind.EndOfInput
			&& start.Offset == _rootToken.Start.Offset
			&& path.Count > 1
			&& !IsReservedWord(_rootLexer.Raw(_rootToken))
			&& (_token.Kind == TokenKind.EndOfInput || (_token.Kind == TokenKind.LeftBracket && !_token.SpaceBefore));

	private void ReadRootAsValue()
	{
		_lexer = _rootLexer;
		_token = _rootToken;
		_ahead = null;
		_frames.Clear();
		_nodes = 0;
		_valueDepth = 1;
		_step = Step.Value;
	}

	// The keyword form is a string followed by the word as; otherwise import is a key with a label.
	private bool IsImport()
	{
		Token next = _lexer.Next();
		_ahead = next;
		return next.Kind == TokenKind.Identifier && _lexer.Raw(next).SequenceEqual("as"u8);
	}

	// Takes one key or label; raw and multi-line strings are refused.
	private bool ReadSegment(List<(string Name, TextPosition At)> path, string expected)
	{
		if (_token.Kind is TokenKind.RawString or TokenKind.MultilineString)
		{
			return Fail(DiagnosticCodes.GBLD0206, _token.Start);
		}

		if (_token.Kind is not (TokenKind.Identifier or TokenKind.QuotedString))
		{
			return Expected(expected);
		}

		if (!CheckName(_token.ByteLength, _token.Start))
		{
			return false;
		}

		path.Add((_lexer.GetText(_token), _token.Start));
		Advance();
		return true;
	}

	// Walks the key path, making the implied maps, and takes the last key for the value to come.
	private bool Reserve(MapFrame frame, List<(string Name, TextPosition At)> path, bool removed, TextPosition start)
	{
		if (!removed && frame.Declares(path[0].Name))
		{
			return Fail(DiagnosticCodes.GBLD0414, path[0].At, path[0].Name);
		}

		MapBuilder map = removed ? new MapBuilder() : frame.Map;
		for (int index = 0; index < path.Count - 1; index++)
		{
			(string name, TextPosition at) = path[index];
			if (!map.TryGet(name, out object? existing))
			{
				if (!CountNode(at))
				{
					return false;
				}

				existing = new MapBuilder();
				map.Add(name, existing, at);
			}

			if (existing is not MapBuilder child)
			{
				return Fail(DiagnosticCodes.GBLD0302, start, name);
			}

			map = child;
		}

		string key = path[^1].Name;
		if (map.TryGet(key, out _))
		{
			return Fail(DiagnosticCodes.GBLD0302, start, key);
		}

		map.Add(key, null, path[^1].At);
		frame.Target = map;
		frame.Key = key;
		return true;
	}

	private void ReadElement()
	{
		if (IsOperator("..."u8))
		{
			if (ReadsFullSyntax(out FullProfileSyntax? spread))
			{
				spread.ReadSpread(ref this, _frames[^1].Depth + 1);
			}
			else
			{
				Refuse("a spread", _token.Start);
			}

			return;
		}

		_valueDepth = _frames[^1].Depth + 1;
		_step = Step.Value;
	}

	private void OpenMap(int depth)
		=> Open(new MapFrame { Depth = depth, Closer = TokenKind.RightBrace });

	// The current token opens the map or list.
	private void Open(ContainerFrame frame)
	{
		if (CountNode(_token.Start))
		{
			frame.Start = _token.Start;
			Advance();
			_frames.Add(frame);
			StartContent(frame);
		}
	}

	// The first token inside a container.
	private void StartContent(ContainerFrame frame)
	{
		if (_token.Kind == frame.Separator)
		{
			Fail(DiagnosticCodes.GBLD0204, _token.Start);
		}
		else
		{
			ContinueContent(frame);
		}
	}

	// The token may close the container; otherwise it starts an entry or element.
	private void ContinueContent(ContainerFrame frame)
	{
		if (_token.Kind == frame.Closer)
		{
			Close(frame);
		}
		else if (_token.Kind == TokenKind.Error)
		{
			_step = Step.Stopped;
		}
		else
		{
			_step = frame is MapFrame ? Step.Entry : Step.Element;
		}
	}

	private void Close(ContainerFrame frame)
	{
		_value = frame.Build(Positions);
		Positions?.Values.Add(_value, frame.Start);
		_frames.RemoveAt(_frames.Count - 1);
		// The entries of the root end with the input; any other container ends with a token.
		if (frame.Closer == TokenKind.EndOfInput)
		{
			_step = Step.Stopped;
		}
		else
		{
			Advance();
			_step = Step.Completed;
		}
	}

	// A value is complete and the current token follows it.
	private void Complete()
	{
		if (_frames.Count == 0)
		{
			EndRootValue();
			return;
		}

		if (_frames[^1] is SyntaxFrame syntax)
		{
			syntax.Run(ref this);
			return;
		}

		if (_frames[^1] is TagFrame tag)
		{
			CompleteTag(tag);
			return;
		}

		ContainerFrame frame = (ContainerFrame)_frames[^1];
		frame.Add(_value);
		if (_token.Kind == frame.Separator)
		{
			Advance();
			StartContent(frame);
		}
		else if (_token.Kind == frame.Closer || _token.LineBreakBefore)
		{
			ContinueContent(frame);
		}
		else if ((_token.Kind is TokenKind.EndOfInput or TokenKind.Directive or TokenKind.Comma or TokenKind.Semicolon) || IsCloser(_token.Kind))
		{
			Expected(frame is ListFrame ? "',' or ']'" : "';' or '}'");
		}
		else
		{
			Fail(DiagnosticCodes.GBLD0203, _token.Start);
		}
	}

	private void EndRootValue()
	{
		_step = Step.Stopped;
		if (_token.Kind == TokenKind.EndOfInput)
		{
			return;
		}

		if (_token.LineBreakBefore || (_token.Kind is TokenKind.Directive or TokenKind.Comma or TokenKind.Semicolon) || IsCloser(_token.Kind))
		{
			Expected("the end of the document");
		}
		else
		{
			Fail(DiagnosticCodes.GBLD0203, _token.Start);
		}
	}
}

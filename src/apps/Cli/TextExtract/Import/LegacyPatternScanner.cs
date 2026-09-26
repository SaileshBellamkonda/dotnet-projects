// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Translates legacy regular-expression text into TextExtract pattern text in one linear left-to-right scan.
/// </summary>
/// <remarks>
/// <para>
/// The scan keeps three small pieces of state: whether it is inside a character class, whether the next class member is
/// the first one, and whether the previous token was a quantifier. A backslash and the character after it are copied as
/// a pair, except before a dollar sign of a rule (the legacy substitution ignores backslashes). The text is never
/// matched with a regular expression, so the scan cannot backtrack.
/// </para>
/// <para>
/// For a rule the scan substitutes <c>$$</c> and <c>${NAME}</c>; for a rule and a value body it escapes a brace that
/// touches another brace or a reference; for every mode it rewrites <c>{,m}</c> outside a character class to
/// <c>{0,m}</c> and records the first construct that has no spelling with the same meaning in the target dialect. A
/// reference that passed the reference checks but stands inside a character class of a rule is such a construct: the
/// converted <c>[{{NAME}}]</c> would be read as a class of ordinary characters.
/// </para>
/// </remarks>
internal sealed class LegacyPatternScanner
{
	private const int AFTER_NOTHING = 0;
	private const int AFTER_QUANTIFIER = 1;
	private const int AFTER_MODIFIER = 2;

	private readonly string _text;
	private readonly LegacyPatternMode _mode;
	private readonly LegacyValueTable? _values;
	private readonly StringBuilder _output;
	private readonly List<string> _rewrites = [];
	private string? _construct;
	private string? _failureCode;
	private string? _failureName;
	private int _index;
	private bool _inClass;
	private bool _atFirstMember;
	private int _previous;

	private LegacyPatternScanner(string text, LegacyPatternMode mode, LegacyValueTable? values)
	{
		_text = text;
		_mode = mode;
		_values = values;
		_output = new StringBuilder(text.Length + 16);
	}

	/// <summary>
	/// Translates a piece of legacy regular-expression text.
	/// </summary>
	/// <param name="text">The text; for a rule, the pattern without its leading caret.</param>
	/// <param name="mode">The kind of text.</param>
	/// <param name="values">The declared values; required for <see cref="LegacyPatternMode.Rule"/>, ignored otherwise.</param>
	/// <returns>The translation.</returns>
	internal static LegacyTranslation Translate(string text, LegacyPatternMode mode, LegacyValueTable? values)
	{
		LegacyPatternScanner scanner = new(text, mode, values);
		return scanner.Run();
	}

	private LegacyTranslation Run()
	{
		while (_index < _text.Length && _failureCode is null)
		{
			Step();
		}

		return new LegacyTranslation(_output.ToString(), _construct, _failureCode, _failureName, _rewrites);
	}

	private void Step()
	{
		int previous = _previous;
		_previous = AFTER_NOTHING;

		char c = _text[_index];
		if (c == '\\')
		{
			CopyBackslash();
		}
		else if (c == '$' && _mode == LegacyPatternMode.Rule)
		{
			SubstituteDollar();
		}
		else if (_inClass)
		{
			CopyClassCharacter(c);
		}
		else
		{
			CopyOutsideClass(c, previous);
		}
	}

	private void CopyBackslash()
	{
		if (_index + 1 >= _text.Length)
		{
			_output.Append('\\');
			_index++;
			return;
		}

		char next = _text[_index + 1];
		if (_mode == LegacyPatternMode.Rule && next == '$')
		{
			// The legacy substitution ignores the backslash: only the backslash is copied here, and the dollar sign is read on
			// the next step. A reference directly after a backslash would silently become an escaped brace, so it is refused.
			if (_index + 2 < _text.Length && _text[_index + 2] == '{')
			{
				Fail(ImportDiagnosticCodes.TX3025, null);
				return;
			}

			_output.Append('\\');
			_index++;
			_atFirstMember = false;
			return;
		}

		NoteEscape(next);
		_output.Append('\\').Append(next);
		_index += 2;
		_atFirstMember = false;
	}

	private void NoteEscape(char next)
	{
		if (!_inClass && next is >= '1' and <= '9')
		{
			NoteConstruct("a numbered back-reference (\\" + next + ")");
		}
		else if (next is 'Z' or 'U' or 'N')
		{
			NoteConstruct("the escape \\" + next);
		}
	}

	private void SubstituteDollar()
	{
		char next = _index + 1 < _text.Length ? _text[_index + 1] : '\0';
		if (next == '$')
		{
			_output.Append('$');
			_index += 2;
			_atFirstMember = false;
			return;
		}

		int close = next == '{' ? _text.IndexOf('}', _index + 2) : -1;
		if (close < 0)
		{
			Fail(ImportDiagnosticCodes.TX3025, null);
			return;
		}

		string name = _text.Substring(_index + 2, close - _index - 2);
		if (_values is not null && _values.TryGetValue(name, out LegacyValue? value))
		{
			_output.Append("{{").Append(name).Append("}}").Append(value.Suffix);
		}
		else if (_values is not null && _values.IsRejected(name))
		{
			_output.Append("{{").Append(name).Append("}}");
		}
		else
		{
			Fail(ImportDiagnosticCodes.TX3026, name);
			return;
		}

		if (_inClass)
		{
			NoteConstruct("a field reference inside a character class");
		}

		_index = close + 1;
		_atFirstMember = false;
	}

	private void CopyClassCharacter(char c)
	{
		char next = _index + 1 < _text.Length ? _text[_index + 1] : '\0';
		if (c == ']' && !_atFirstMember)
		{
			_inClass = false;
			_output.Append(c);
			_index++;
			return;
		}

		if (c == '[')
		{
			NoteConstruct(next == ':' ? "a POSIX character class ([[:name:]])" : "a '[' nested inside a character class");
		}
		else if ((c is '&' or '|' or '~' or '-') && next == c)
		{
			NoteConstruct("the set operator '" + c + c + "' inside a character class");
		}

		if (c == '{')
		{
			CopyBrace();
			return;
		}

		_output.Append(c);
		_index++;
		_atFirstMember = false;
	}

	private void CopyOutsideClass(char c, int previous)
	{
		switch (c)
		{
			case '[':
				OpenClass();
				break;
			case '(':
				CopyGroupOpening();
				break;
			case '*':
			case '+':
			case '?':
				CopyQuantifier(c, previous);
				break;
			case '{':
				CopyBrace();
				break;
			default:
				_output.Append(c);
				_index++;
				break;
		}
	}

	private void OpenClass()
	{
		_output.Append('[');
		_index++;
		_inClass = true;
		_atFirstMember = true;
		if (_index < _text.Length && _text[_index] == '^')
		{
			_output.Append('^');
			_index++;
		}
	}

	private void CopyGroupOpening()
	{
		if (_index + 1 < _text.Length && _text[_index + 1] == '?')
		{
			NoteGroupConstruct(_index + 2);
			_output.Append("(?");
			_index += 2;
			return;
		}

		_output.Append('(');
		_index++;
	}

	private void NoteGroupConstruct(int kindIndex)
	{
		if (kindIndex >= _text.Length)
		{
			return;
		}

		char kind = _text[kindIndex];
		char following = kindIndex + 1 < _text.Length ? _text[kindIndex + 1] : '\0';
		if (kind == 'P')
		{
			NoteConstruct(following switch
			{
				'<' => "a named group ((?P<name>...))",
				'=' => "a named back-reference ((?P=name))",
				_ => "a Python-specific group ((?P...))",
			});
		}
		else if (kind == '>')
		{
			NoteConstruct("an atomic group ((?>...))");
		}
		else if (kind == '(')
		{
			NoteConstruct("a conditional group ((?(...)...))");
		}
		else if (char.IsAsciiLetter(kind) || kind == '-')
		{
			int end = kindIndex;
			while (end < _text.Length && (char.IsAsciiLetter(_text[end]) || _text[end] == '-'))
			{
				end++;
			}

			if (end < _text.Length && (_text[end] is ')' or ':'))
			{
				NoteConstruct("an inline flag group ((?" + _text.Substring(kindIndex, end - kindIndex) + _text[end] + "...))");
			}
		}
	}

	private void CopyQuantifier(char c, int previous)
	{
		_output.Append(c);
		_index++;
		if (previous == AFTER_QUANTIFIER && c == '?')
		{
			_previous = AFTER_MODIFIER;
		}
		else if (previous == AFTER_QUANTIFIER && c == '+')
		{
			NoteConstruct("a possessive quantifier");
			_previous = AFTER_MODIFIER;
		}
		else
		{
			_previous = AFTER_QUANTIFIER;
		}
	}

	private void CopyBrace()
	{
		char next = _index + 1 < _text.Length ? _text[_index + 1] : '\0';
		if (EscapesBrace(next))
		{
			_output.Append("\\{");
			_index++;
			_atFirstMember = false;
			return;
		}

		if (!_inClass && TryCopyBraceQuantifier())
		{
			return;
		}

		_output.Append('{');
		_index++;
		_atFirstMember = false;
	}

	private bool EscapesBrace(char next)
	{
		if (_mode == LegacyPatternMode.Index)
		{
			return false;
		}

		return next == '{'
			|| (_mode == LegacyPatternMode.Rule && next == '$' && _index + 2 < _text.Length && _text[_index + 2] == '{');
	}

	private bool TryCopyBraceQuantifier()
	{
		int cursor = _index + 1;
		int lowStart = cursor;
		while (cursor < _text.Length && char.IsAsciiDigit(_text[cursor]))
		{
			cursor++;
		}

		string low = _text.Substring(lowStart, cursor - lowStart);
		string high = string.Empty;
		bool hasComma = cursor < _text.Length && _text[cursor] == ',';
		if (hasComma)
		{
			cursor++;
			int highStart = cursor;
			while (cursor < _text.Length && char.IsAsciiDigit(_text[cursor]))
			{
				cursor++;
			}

			high = _text.Substring(highStart, cursor - highStart);
		}

		if (cursor >= _text.Length || _text[cursor] != '}')
		{
			return false;
		}

		if (low.Length > 0)
		{
			_output.Append(_text, _index, cursor + 1 - _index);
		}
		else if (hasComma && high.Length > 0)
		{
			_output.Append("{0,").Append(high).Append('}');
			_rewrites.Add(high);
		}
		else
		{
			return false;
		}

		_index = cursor + 1;
		_previous = AFTER_QUANTIFIER;
		return true;
	}

	private void NoteConstruct(string construct) => _construct ??= construct;

	private void Fail(string code, string? name)
	{
		_failureCode = code;
		_failureName = name;
	}
}

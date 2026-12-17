// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract.Reading;

internal sealed partial class TemplateReader
{
	private void ReadField(Token keyword)
	{
		if (RejectAfterExamples(keyword))
		{
			return;
		}

		if (_currentState is not null)
		{
			_diagnostics.Add(DiagnosticFactory.FieldAfterState(_lineNumber, keyword.Column));
			return;
		}

		if (_tokens.Count < 3 || _tokens[1].Kind != TokenKind.Word || _tokens[2].Kind != TokenKind.Pattern)
		{
			_diagnostics.Add(DiagnosticFactory.MalformedField(_lineNumber, keyword.Column));
			return;
		}

		Token name = _tokens[1];
		Token pattern = _tokens[2];
		if (Keywords.IsReserved(name.Text))
		{
			_diagnostics.Add(DiagnosticFactory.ReservedName(_lineNumber, name.Column, name.Text));
			return;
		}

		if (!NameRules.IsValidFieldName(name.Text, _limits.MaxNameChars))
		{
			_diagnostics.Add(DiagnosticFactory.InvalidFieldName(_lineNumber, name.Column, name.Text, _limits.MaxNameChars));
			return;
		}

		if (_fieldsIgnoringCase.TryGetValue(name.Text, out FieldDeclaration? existing))
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateField(_lineNumber, name.Column, name.Text, existing.Line));
			return;
		}

		FieldOptionSet options = ReadFieldOptions();
		ReportIncompatibleOptions(options);
		CheckDefaultValue(name, options);
		bool patternRejected = CheckFieldPattern(pattern);

		if (_fields.Count >= _limits.MaxFields)
		{
			_diagnostics.Add(DiagnosticFactory.TooManyFields(_lineNumber, keyword.Column, _limits.MaxFields));
			_stopped = true;
			return;
		}

		FieldDeclaration field = new()
		{
			Name = name.Text,
			Line = _lineNumber,
			NameColumn = name.Column,
			Pattern = pattern.Text,
			PatternColumn = pattern.Column,
			Index = _fields.Count,
			IsCarry = options.CarryColumn != 0,
			IsBackfill = options.BackfillColumn != 0,
			IsCollect = options.CollectColumn != 0,
			IsRequired = options.RequiredColumn != 0,
			IsKey = options.KeyColumn != 0,
			Placeholder = options.Placeholder,
			Type = options.Type,
			Default = options.Default,
			IsPatternRejected = patternRejected,
		};
		_fields.Add(field);
		_fieldsIgnoringCase.Add(field.Name, field);
	}

	private FieldOptionSet ReadFieldOptions()
	{
		FieldOptionSet options = new();
		int index = 3;
		while (index < _tokens.Count)
		{
			Token token = _tokens[index];
			if (token.Kind != TokenKind.Word)
			{
				_diagnostics.Add(DiagnosticFactory.UnexpectedToken(_lineNumber, token.Column, token.GetRaw(_line)));
				break;
			}

			switch (token.Text)
			{
				case Keywords.CARRY:
					RecordOption(ref options.CarryColumn, token);
					index++;
					break;
				case Keywords.BACKFILL:
					RecordOption(ref options.BackfillColumn, token);
					index++;
					break;
				case Keywords.COLLECT:
					RecordOption(ref options.CollectColumn, token);
					index++;
					break;
				case Keywords.REQUIRED:
					RecordOption(ref options.RequiredColumn, token);
					index++;
					break;
				case Keywords.KEY:
					RecordOption(ref options.KeyColumn, token);
					index++;
					break;
				case Keywords.PLACEHOLDER:
					index = ReadPlaceholderOption(options, index);
					break;
				case Keywords.AS when _formatVersion >= 2:
					index = ReadTypeOption(options, index);
					break;
				case Keywords.DEFAULT when _formatVersion >= 3:
					index = ReadDefaultOption(options, index);
					break;
				default:
					_diagnostics.Add(DiagnosticFactory.UnknownFieldOption(_lineNumber, token.Column, token.Text, _formatVersion, NameSuggestion.FieldOption(token.Text, _formatVersion)));
					index++;
					break;
			}
		}

		return options;
	}

	private void RecordOption(ref int column, Token token)
	{
		if (column != 0)
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateFieldOption(_lineNumber, token.Column, token.Text));
			return;
		}

		column = token.Column;
	}

	private int ReadPlaceholderOption(FieldOptionSet options, int index)
	{
		Token token = _tokens[index];
		bool hasText = index + 1 < _tokens.Count && _tokens[index + 1].Kind == TokenKind.String;
		if (options.PlaceholderColumn != 0)
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateFieldOption(_lineNumber, token.Column, token.Text));
			return index + (hasText ? 2 : 1);
		}

		if (!hasText)
		{
			_diagnostics.Add(DiagnosticFactory.PlaceholderNeedsText(_lineNumber, token.Column));
			return index + 1;
		}

		options.PlaceholderColumn = token.Column;
		options.Placeholder = _tokens[index + 1].Text;
		return index + 2;
	}

	private int ReadTypeOption(FieldOptionSet options, int index)
	{
		Token token = _tokens[index];
		bool hasWord = index + 1 < _tokens.Count && _tokens[index + 1].Kind == TokenKind.Word;
		if (options.AsColumn != 0)
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateFieldOption(_lineNumber, token.Column, token.Text));
			return index + (hasWord ? 2 : 1);
		}

		if (!hasWord)
		{
			_diagnostics.Add(DiagnosticFactory.TypeNeedsName(_lineNumber, token.Column));
			return index + 1;
		}

		Token operand = _tokens[index + 1];
		if (!FieldTypeWords.TryParse(operand.Text, _formatVersion, out FieldType type))
		{
			_diagnostics.Add(DiagnosticFactory.UnknownFieldType(_lineNumber, operand.Column, operand.Text, _formatVersion, NameSuggestion.TypeWord(operand.Text, _formatVersion)));
			return index + 2;
		}

		options.AsColumn = token.Column;
		options.Type = type;
		return index + 2;
	}

	private int ReadDefaultOption(FieldOptionSet options, int index)
	{
		Token token = _tokens[index];
		bool hasText = index + 1 < _tokens.Count && _tokens[index + 1].Kind == TokenKind.String;
		if (options.DefaultColumn != 0)
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateFieldOption(_lineNumber, token.Column, token.Text));
			return index + (hasText ? 2 : 1);
		}

		if (!hasText)
		{
			_diagnostics.Add(DiagnosticFactory.DefaultNeedsText(_lineNumber, token.Column));
			return index + 1;
		}

		options.DefaultColumn = token.Column;
		options.DefaultTextColumn = _tokens[index + 1].Column;
		options.Default = _tokens[index + 1].Text;
		return index + 2;
	}

	// A default that does not fit the type of its field would leave every cell it fills without a typed form; the empty text fills nothing.
	private void CheckDefaultValue(Token name, FieldOptionSet options)
	{
		if (options.Type == FieldType.Text || options.Default is not { Length: > 0 } text)
		{
			return;
		}

		if (TypeConversion.Convert(options.Type, text, _formatVersion) is null)
		{
			_diagnostics.Add(DiagnosticFactory.InvalidDefaultValue(_lineNumber, options.DefaultTextColumn, name.Text, FieldTypeWords.GetWord(options.Type)));
		}
	}

	private void ReportIncompatibleOptions(FieldOptionSet options)
	{
		if (options.PlaceholderColumn != 0 && options.CollectColumn == 0)
		{
			_diagnostics.Add(DiagnosticFactory.PlaceholderNeedsCollect(_lineNumber, options.PlaceholderColumn));
		}

		if (options.BackfillColumn != 0)
		{
			ReportIncompatible(options.BackfillColumn, Keywords.BACKFILL, Keywords.COLLECT, options.CollectColumn);
			ReportIncompatible(options.BackfillColumn, Keywords.BACKFILL, Keywords.REQUIRED, options.RequiredColumn);
			ReportIncompatible(options.BackfillColumn, Keywords.BACKFILL, Keywords.CARRY, options.CarryColumn);
			ReportIncompatible(options.BackfillColumn, Keywords.BACKFILL, Keywords.KEY, options.KeyColumn);
		}

		if (options.KeyColumn != 0)
		{
			ReportIncompatible(options.KeyColumn, Keywords.KEY, Keywords.COLLECT, options.CollectColumn);
		}

		if (options.AsColumn != 0)
		{
			ReportIncompatible(options.AsColumn, Keywords.AS, Keywords.COLLECT, options.CollectColumn);
		}

		if (options.DefaultColumn != 0)
		{
			ReportIncompatible(options.DefaultColumn, Keywords.DEFAULT, Keywords.COLLECT, options.CollectColumn);
			ReportIncompatible(options.DefaultColumn, Keywords.DEFAULT, Keywords.KEY, options.KeyColumn);
			ReportIncompatible(options.DefaultColumn, Keywords.DEFAULT, Keywords.REQUIRED, options.RequiredColumn);
		}
	}

	private void ReportIncompatible(int column, string first, string second, int secondColumn)
	{
		if (secondColumn != 0)
		{
			_diagnostics.Add(DiagnosticFactory.IncompatibleOptions(_lineNumber, column, first, second));
		}
	}

	private bool CheckFieldPattern(Token pattern)
	{
		if (pattern.Text.Length == 0)
		{
			_diagnostics.Add(DiagnosticFactory.EmptyFieldPattern(_lineNumber, pattern.Column));
			return true;
		}

		if (pattern.Text.Length > _limits.MaxPatternChars)
		{
			_diagnostics.Add(DiagnosticFactory.PatternTooLong(_lineNumber, pattern.Column, pattern.Text.Length, _limits.MaxPatternChars));
			return true;
		}

		return false;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Reads a template in two passes: the lines one by one, then the checks that need the whole template.
/// </summary>
/// <remarks>
/// <para>
/// Pass 1 examines every line on its own. The lexer splits it into tokens (a lexical error drops the line), the first
/// directive must be the header, and each directive is read in the order of checks that the specification gives; a
/// directive reports at most one syntax problem. Pass 2 (<see cref="TemplateChecker"/>) runs only if reading was not
/// stopped by one of the limits of the counts. A template with any error diagnostic is rejected as a whole.
/// </para>
/// <para>
/// In a template of format version 2 or later the lines <c>example</c>, <c>input</c> and <c>expect</c> are read by an
/// <see cref="ExampleBlockReader"/>, which also checks their fields and values after the last line and builds the model of the
/// examples; in a template of version 1 these words are unknown keywords. In a template of version 3 the line <c>fragment</c>
/// declares a named pattern and the field option <c>default</c> is read; before version 3 both are unknown.
/// </para>
/// <para>
/// An instance reads one text and is not reused.
/// </para>
/// </remarks>
internal sealed class TemplateReader
{
	private readonly TemplateOptions _options;
	private readonly TemplateLimits _limits;
	private readonly DiagnosticBag _diagnostics = new();
	private readonly List<Token> _tokens = [];
	private readonly List<FragmentDeclaration> _fragments = [];
	private readonly Dictionary<string, FragmentDeclaration> _fragmentsIgnoringCase = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<FieldDeclaration> _fields = [];
	private readonly Dictionary<string, FieldDeclaration> _fieldsIgnoringCase = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<StateDeclaration> _acceptedStates = [];
	private readonly Dictionary<string, StateDeclaration> _statesByName = new(StringComparer.Ordinal);
	private readonly List<RuleDeclaration> _rules = [];
	private readonly ExampleBlockReader _examples;

	private string _line = string.Empty;
	private int _lineNumber;
	private bool _stopped;
	private bool _firstDirectiveSeen;
	private bool _headerSeen;
	private int _atEndLine;
	private AtEndBehavior _atEnd = AtEndBehavior.Emit;
	private StateDeclaration? _currentState;
	private int _ruleCount;
	private int _formatVersion = 1;
	private string _headerLine = string.Empty;
	private Token _headerVersion;

	private TemplateReader(TemplateOptions options)
	{
		_options = options;
		_limits = options.Limits;
		_examples = new ExampleBlockReader(_diagnostics);
	}

	/// <summary>
	/// Reads a template text.
	/// </summary>
	/// <param name="source">The template text.</param>
	/// <param name="options">The validated options.</param>
	/// <returns>The template when the text has no error, and every diagnostic found.</returns>
	internal static TemplateParseResult Read(string source, TemplateOptions options) => new TemplateReader(options).Run(source);

	private TemplateParseResult Run(string source)
	{
		if (source.Length > _limits.MaxTemplateChars)
		{
			_diagnostics.Add(DiagnosticFactory.TextTooLarge(source.Length, _limits.MaxTemplateChars));
			return new TemplateParseResult(null, _diagnostics.ToSortedList());
		}

		ReadLines(source);
		if (!_firstDirectiveSeen)
		{
			_diagnostics.Add(DiagnosticFactory.MissingHeader(1, 1));
		}

		CompiledRule?[] compiledRules = [];
		int backtrackingRuleCount = 0;
		if (!_stopped)
		{
			TemplateChecker checker = new(_options, _formatVersion, _fragments, _fields, _acceptedStates, _rules, _diagnostics);
			checker.Check();
			compiledRules = checker.CompiledRules;
			backtrackingRuleCount = checker.BacktrackingRuleCount;
			_examples.CheckPairs(_fields, _formatVersion);
		}

		IReadOnlyList<Diagnostic> diagnostics = _diagnostics.ToSortedList();
		if (_diagnostics.HasErrors)
		{
			return new TemplateParseResult(null, diagnostics);
		}

		return new TemplateParseResult(Assemble(compiledRules, backtrackingRuleCount), diagnostics);
	}

	private TextExtractTemplate Assemble(CompiledRule?[] compiledRules, int backtrackingRuleCount)
	{
		FieldDefinition[] definitions = new FieldDefinition[_fields.Count];
		for (int i = 0; i < definitions.Length; i++)
		{
			FieldDeclaration field = _fields[i];
			definitions[i] = new FieldDefinition(
				field.Name,
				field.ExpandedPattern ?? field.Pattern,
				field.IsCarry,
				field.IsBackfill,
				field.IsCollect,
				field.IsRequired,
				field.IsKey,
				field.Placeholder,
				field.Type,
				field.Default,
				field.Line,
				field.NameColumn);
		}

		List<CompiledRule>[] rulesByState = new List<CompiledRule>[_acceptedStates.Count];
		for (int i = 0; i < rulesByState.Length; i++)
		{
			rulesByState[i] = [];
		}

		for (int i = 0; i < _rules.Count; i++)
		{
			rulesByState[_rules[i].State.Index].Add(compiledRules[i]!);
		}

		CompiledState[] states = new CompiledState[_acceptedStates.Count];
		for (int i = 0; i < states.Length; i++)
		{
			StateDeclaration state = _acceptedStates[i];
			states[i] = new CompiledState(state.Name, [.. rulesByState[i]], state.Line, state.NameColumn);
		}

		return new TextExtractTemplate(definitions, states, _atEnd, backtrackingRuleCount, _options.MatchTimeout, _formatVersion, _examples.Build(_fields, _formatVersion));
	}

	private void ReadLines(string source)
	{
		int position = source.Length > 0 && source[0] == '﻿' ? 1 : 0;
		int lineNumber = 0;
		while (position < source.Length && !_stopped)
		{
			int end = position;
			while (end < source.Length && source[end] is not ('\n' or '\r'))
			{
				end++;
			}

			lineNumber++;
			ReadLine(source.Substring(position, end - position), lineNumber);

			if (end < source.Length)
			{
				end += source[end] == '\r' && end + 1 < source.Length && source[end + 1] == '\n' ? 2 : 1;
			}

			position = end;
		}
	}

	private void ReadLine(string line, int lineNumber)
	{
		_line = line;
		_lineNumber = lineNumber;
		_tokens.Clear();
		if (!LineLexer.TryTokenize(line, lineNumber, false, _tokens, out Diagnostic error))
		{
			_diagnostics.Add(error);
			return;
		}

		if (_tokens.Count == 0)
		{
			return;
		}

		Token first = _tokens[0];
		if (!_firstDirectiveSeen)
		{
			_firstDirectiveSeen = true;
			if (!first.IsWord(Keywords.TEXTEXTRACT))
			{
				_diagnostics.Add(DiagnosticFactory.MissingHeader(lineNumber, first.Column));
			}
		}

		if (first.Kind != TokenKind.Word)
		{
			_diagnostics.Add(DiagnosticFactory.ExpectedKeyword(lineNumber, first.Column, Keywords.TEMPLATE_DIRECTIVES));
			return;
		}

		switch (first.Text)
		{
			case Keywords.TEXTEXTRACT:
				ReadHeader(first);
				break;
			case Keywords.FIELD:
				ReadField(first);
				break;
			case Keywords.FRAGMENT when _formatVersion >= 3:
				ReadFragment(first);
				break;
			case Keywords.AT_END:
				ReadAtEnd(first);
				break;
			case Keywords.STATE:
				ReadState(first);
				break;
			case Keywords.MATCH:
				ReadMatch(first);
				break;
			case Keywords.EXAMPLE when _formatVersion >= 2:
				ReadExample(first);
				break;
			case Keywords.INPUT when _formatVersion >= 2:
				ReadInput(first);
				break;
			case Keywords.EXPECT when _formatVersion >= 2:
				_examples.ReadExpect(first, _tokens, _lineNumber);
				break;
			default:
				_diagnostics.Add(DiagnosticFactory.UnknownKeyword(lineNumber, first.Column, first.Text, NameSuggestion.Keyword(first.Text, _formatVersion)));
				break;
		}
	}

	private void ReadHeader(Token keyword)
	{
		if (_headerSeen)
		{
			string firstVersion = _headerVersion.Length == 0 ? string.Empty : _headerVersion.GetRaw(_headerLine);
			_diagnostics.Add(DiagnosticFactory.DuplicateHeader(_lineNumber, keyword.Column, Keywords.TEXTEXTRACT, firstVersion));
			return;
		}

		_headerSeen = true;
		if (_tokens.Count < 2)
		{
			_diagnostics.Add(DiagnosticFactory.UnsupportedVersion(_lineNumber, keyword.EndColumn, string.Empty));
			return;
		}

		Token version = _tokens[1];
		_headerLine = _line;
		_headerVersion = version;
		int accepted = version.IsWord("3") ? 3 : version.IsWord("2") ? 2 : version.IsWord("1") ? 1 : 0;
		if (accepted == 0)
		{
			_diagnostics.Add(DiagnosticFactory.UnsupportedVersion(_lineNumber, version.Column, version.GetRaw(_line)));
			return;
		}

		_formatVersion = accepted;
		ReportExtraTokens(2);
	}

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

	private void ReadFragment(Token keyword)
	{
		if (RejectAfterExamples(keyword))
		{
			return;
		}

		if (_currentState is not null)
		{
			_diagnostics.Add(DiagnosticFactory.FragmentAfterState(_lineNumber, keyword.Column));
			return;
		}

		if (_tokens.Count < 3 || _tokens[1].Kind != TokenKind.Word || _tokens[2].Kind != TokenKind.Pattern)
		{
			_diagnostics.Add(DiagnosticFactory.MalformedFragment(_lineNumber, keyword.Column));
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
			_diagnostics.Add(DiagnosticFactory.InvalidFragmentName(_lineNumber, name.Column, name.Text, _limits.MaxNameChars));
			return;
		}

		if (_fragmentsIgnoringCase.TryGetValue(name.Text, out FragmentDeclaration? existing))
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateFragment(_lineNumber, name.Column, name.Text, existing.Line));
			return;
		}

		FragmentDeclaration fragment = new()
		{
			Name = name.Text,
			Line = _lineNumber,
			NameColumn = name.Column,
			Pattern = pattern.Text,
			PatternColumn = pattern.Column,
			IsRejected = IsFragmentLiteralRejected(pattern),
		};
		_fragments.Add(fragment);
		_fragmentsIgnoringCase.Add(fragment.Name, fragment);
		ReportExtraTokens(3);
	}

	private bool IsFragmentLiteralRejected(Token pattern)
	{
		if (pattern.Text.Length == 0)
		{
			_diagnostics.Add(DiagnosticFactory.EmptyFragmentPattern(_lineNumber, pattern.Column));
			return true;
		}

		if (pattern.Text.Length > _limits.MaxPatternChars)
		{
			_diagnostics.Add(DiagnosticFactory.PatternTooLong(_lineNumber, pattern.Column, pattern.Text.Length, _limits.MaxPatternChars));
			return true;
		}

		return false;
	}

	private void ReadAtEnd(Token keyword)
	{
		if (_tokens.Count < 2 || !(_tokens[1].IsWord(Keywords.EMIT) || _tokens[1].IsWord(Keywords.DISCARD)))
		{
			_diagnostics.Add(DiagnosticFactory.MalformedAtEnd(_lineNumber, keyword.Column));
			return;
		}

		if (_atEndLine != 0)
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateAtEnd(_lineNumber, keyword.Column, _atEndLine));
			return;
		}

		_atEndLine = _lineNumber;
		_atEnd = _tokens[1].IsWord(Keywords.DISCARD) ? AtEndBehavior.Discard : AtEndBehavior.Emit;
		ReportExtraTokens(2);
	}

	private void ReadState(Token keyword)
	{
		if (RejectAfterExamples(keyword))
		{
			return;
		}

		if (_tokens.Count < 2 || _tokens[1].Kind != TokenKind.Word)
		{
			_diagnostics.Add(DiagnosticFactory.MalformedState(_lineNumber, keyword.Column));
			_currentState = CreateRejectedState(string.Empty, keyword.Column);
			return;
		}

		Token name = _tokens[1];
		bool rejected = true;
		if (Keywords.IsReserved(name.Text))
		{
			_diagnostics.Add(DiagnosticFactory.ReservedName(_lineNumber, name.Column, name.Text));
		}
		else if (!NameRules.IsValidStateName(name.Text, _limits.MaxNameChars))
		{
			_diagnostics.Add(DiagnosticFactory.InvalidStateName(_lineNumber, name.Column, name.Text, _limits.MaxNameChars));
		}
		else if (_statesByName.TryGetValue(name.Text, out StateDeclaration? existing))
		{
			_diagnostics.Add(DiagnosticFactory.DuplicateState(_lineNumber, name.Column, name.Text, existing.Line));
		}
		else
		{
			rejected = false;
		}

		if (rejected)
		{
			_currentState = CreateRejectedState(name.Text, name.Column);
			return;
		}

		if (_acceptedStates.Count >= _limits.MaxStates)
		{
			_diagnostics.Add(DiagnosticFactory.TooManyStates(_lineNumber, keyword.Column, _limits.MaxStates));
			_stopped = true;
			return;
		}

		StateDeclaration state = new()
		{
			Name = name.Text,
			Line = _lineNumber,
			NameColumn = name.Column,
			IsAccepted = true,
			Index = _acceptedStates.Count,
		};
		_acceptedStates.Add(state);
		_statesByName.Add(state.Name, state);
		_currentState = state;
		ReportExtraTokens(2);
	}

	private bool RejectAfterExamples(Token keyword)
	{
		if (!_examples.IsStarted)
		{
			return false;
		}

		_diagnostics.Add(DiagnosticFactory.DirectiveAfterExamples(_lineNumber, keyword.Column, keyword.Text));
		return true;
	}

	private void ReadExample(Token keyword)
	{
		if (_examples.TryOpen(keyword, _tokens, _lineNumber))
		{
			ReportExtraTokens(2);
		}
	}

	private void ReadInput(Token keyword)
	{
		if (_examples.TryAddInput(keyword, _tokens, _lineNumber))
		{
			ReportExtraTokens(2);
		}
	}

	private StateDeclaration CreateRejectedState(string name, int column) => new()
	{
		Name = name,
		Line = _lineNumber,
		NameColumn = column,
		IsAccepted = false,
		Index = -1,
	};

	private void ReadMatch(Token keyword)
	{
		if (RejectAfterExamples(keyword))
		{
			return;
		}

		if (_currentState is null)
		{
			_diagnostics.Add(DiagnosticFactory.RuleOutsideState(_lineNumber, keyword.Column));
			return;
		}

		if (_tokens.Count < 2 || _tokens[1].Kind != TokenKind.Pattern)
		{
			_diagnostics.Add(DiagnosticFactory.MalformedRule(_lineNumber, keyword.Column));
			return;
		}

		Token pattern = _tokens[1];
		List<ActionItem> actions = [];
		if (_tokens.Count > 2)
		{
			if (!_tokens[2].IsWord(Keywords.THEN))
			{
				_diagnostics.Add(DiagnosticFactory.ExpectedThen(_lineNumber, _tokens[2].Column));
				return;
			}

			if (!TryReadActions(actions))
			{
				return;
			}
		}

		if (!TryClassifyActions(keyword, pattern, actions, out RuleDeclaration? rule))
		{
			return;
		}

		if (_ruleCount >= _limits.MaxRules)
		{
			_diagnostics.Add(DiagnosticFactory.TooManyRules(_lineNumber, keyword.Column, _limits.MaxRules));
			_stopped = true;
			return;
		}

		if (_currentState.RuleCount >= _limits.MaxRulesPerState)
		{
			_diagnostics.Add(DiagnosticFactory.TooManyRulesInState(_lineNumber, keyword.Column, _currentState.Name, _limits.MaxRulesPerState));
			_stopped = true;
			return;
		}

		_ruleCount++;
		_currentState.RuleCount++;
		_rules.Add(rule);
		if (rule.IsOversize)
		{
			_diagnostics.Add(DiagnosticFactory.PatternTooLong(_lineNumber, pattern.Column, pattern.Text.Length, _limits.MaxPatternChars));
		}
	}

	private bool TryReadActions(List<ActionItem> actions)
	{
		Token then = _tokens[2];
		if (_tokens.Count == 3)
		{
			_diagnostics.Add(DiagnosticFactory.UnknownAction(_lineNumber, then.Column, string.Empty));
			return false;
		}

		bool expectAction = true;
		Token lastComma = default;
		int index = 3;
		while (index < _tokens.Count)
		{
			Token token = _tokens[index];
			if (token.Kind == TokenKind.Comma)
			{
				if (expectAction)
				{
					_diagnostics.Add(DiagnosticFactory.MalformedActionList(_lineNumber, token.Column));
					return false;
				}

				expectAction = true;
				lastComma = token;
				index++;
				continue;
			}

			if (!expectAction)
			{
				// A token after a complete action that is not a comma: a word that is not an action is an unknown action,
				// anything else (an action word, a literal) is a missing comma.
				_diagnostics.Add(token.Kind == TokenKind.Word && !Keywords.IsAction(token.Text)
					? DiagnosticFactory.UnknownAction(_lineNumber, token.Column, token.GetRaw(_line))
					: DiagnosticFactory.MalformedActionList(_lineNumber, token.Column));
				return false;
			}

			if (token.Kind != TokenKind.Word || !Keywords.IsAction(token.Text))
			{
				_diagnostics.Add(DiagnosticFactory.UnknownAction(_lineNumber, token.Column, token.GetRaw(_line)));
				return false;
			}

			if (token.Text == Keywords.GOTO)
			{
				if (index + 1 >= _tokens.Count || _tokens[index + 1].Kind != TokenKind.Word)
				{
					_diagnostics.Add(DiagnosticFactory.MissingGotoTarget(_lineNumber, token.Column));
					return false;
				}

				actions.Add(new ActionItem(token, _tokens[index + 1], null));
				index += 2;
			}
			else if (token.Text == Keywords.ABORT && index + 1 < _tokens.Count && _tokens[index + 1].Kind == TokenKind.String)
			{
				actions.Add(new ActionItem(token, default, _tokens[index + 1].Text));
				index += 2;
			}
			else
			{
				actions.Add(new ActionItem(token, default, null));
				index++;
			}

			expectAction = false;
		}

		if (expectAction)
		{
			_diagnostics.Add(DiagnosticFactory.MalformedActionList(_lineNumber, lastComma.Column));
			return false;
		}

		return true;
	}

	private bool TryClassifyActions(Token keyword, Token pattern, List<ActionItem> actions, [NotNullWhen(true)] out RuleDeclaration? rule)
	{
		rule = null;
		List<ActionItem> recordActions = [];
		List<ActionItem> flowActions = [];
		foreach (ActionItem action in actions)
		{
			(Keywords.IsRecordAction(action.Keyword.Text) ? recordActions : flowActions).Add(action);
		}

		if (actions.Count > 1 && flowActions.Exists(static action => action.Keyword.Text == Keywords.ABORT))
		{
			_diagnostics.Add(DiagnosticFactory.AbortCombined(_lineNumber, keyword.Column));
			return false;
		}

		if (recordActions.Count > 1)
		{
			_diagnostics.Add(DiagnosticFactory.ConflictingActions(
				_lineNumber, recordActions[1].Keyword.Column, recordActions[1].Keyword.Text, recordActions[0].Keyword.Text));
			return false;
		}

		if (flowActions.Count > 1)
		{
			_diagnostics.Add(DiagnosticFactory.ConflictingActions(
				_lineNumber, flowActions[1].Keyword.Column, flowActions[1].Keyword.Text, flowActions[0].Keyword.Text));
			return false;
		}

		rule = new RuleDeclaration
		{
			State = _currentState!,
			Line = _lineNumber,
			Literal = pattern.Text,
			LiteralColumn = pattern.Column,
			IsOversize = pattern.Text.Length > _limits.MaxPatternChars,
			RecordAction = recordActions.Count == 0 ? RecordAction.None : ToRecordAction(recordActions[0].Keyword.Text),
			FlowAction = flowActions.Count == 0 ? FlowAction.None : ToFlowAction(flowActions[0].Keyword.Text),
			GotoTarget = flowActions.Count == 0 || flowActions[0].Keyword.Text != Keywords.GOTO ? null : flowActions[0].Target.Text,
			GotoColumn = flowActions.Count == 0 ? 0 : flowActions[0].Target.Column,
			AbortText = flowActions.Count == 0 ? null : flowActions[0].Text,
		};
		return true;
	}

	private static RecordAction ToRecordAction(string word) => word switch
	{
		Keywords.EMIT => RecordAction.Emit,
		Keywords.RESET => RecordAction.Reset,
		_ => RecordAction.ResetAll,
	};

	private static FlowAction ToFlowAction(string word) => word switch
	{
		Keywords.FALL_THROUGH => FlowAction.FallThrough,
		Keywords.GOTO => FlowAction.Goto,
		Keywords.STOP => FlowAction.Stop,
		Keywords.FINISH => FlowAction.Finish,
		_ => FlowAction.Abort,
	};

	private void ReportExtraTokens(int firstExtraIndex)
	{
		if (_tokens.Count > firstExtraIndex)
		{
			Token extra = _tokens[firstExtraIndex];
			_diagnostics.Add(DiagnosticFactory.UnexpectedToken(_lineNumber, extra.Column, extra.GetRaw(_line)));
		}
	}
}

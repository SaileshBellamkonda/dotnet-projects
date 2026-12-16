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

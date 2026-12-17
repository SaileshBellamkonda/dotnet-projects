// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;
using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract.Running;

internal sealed partial class ExtractionRun
{
	/// <summary>
	/// Performs the record action of a rule.
	/// </summary>
	/// <param name="action">The record action.</param>
	/// <returns><see langword="false"/> when the action failed the run (the record limit).</returns>
	private bool PerformRecordAction(RecordAction action)
	{
		switch (action)
		{
			case RecordAction.Emit:
				return Emit(_lineNumber);
			case RecordAction.Reset:
				ClearCells(includeCarried: false);
				return true;
			case RecordAction.ResetAll:
				ClearCells(includeCarried: true);
				return true;
			default:
				return true;
		}
	}

	/// <summary>
	/// Closes the pending record: adds it to the rows if it has content and is satisfied, counts it as suppressed if it has
	/// content but is not satisfied, and in every case clears the cells that are not carried.
	/// </summary>
	/// <param name="line">The input line for a diagnostic, or <c>0</c> for the <c>emit</c> of the end-of-input handling.</param>
	/// <returns><see langword="false"/> when the record limit failed the run.</returns>
	private bool Emit(int line)
	{
		if (HasContent())
		{
			if (IsSatisfied())
			{
				if (_rows.Count >= _limits.MaxRecords)
				{
					Fail(DiagnosticFactory.TooManyRecords(line, _limits.MaxRecords));
					return false;
				}

				_rows.Add(Snapshot());
				NoteEmptyBackfillCells();
				_recordsEmitted++;
			}
			else
			{
				_recordsSuppressed++;
			}
		}

		ClearCells(includeCarried: false);
		return true;
	}

	/// <summary>
	/// Determines whether a scalar cell is non-empty or a list cell holds an item of non-empty text.
	/// </summary>
	private bool HasContent()
	{
		for (int i = 0; i < _fields.Length; i++)
		{
			if (_fields[i].IsCollect ? _nonEmptyItems[i] > 0 : _texts[i].Length > 0)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Determines whether every <c>required</c> field is non-empty in the pending record, carried cells included.
	/// </summary>
	private bool IsSatisfied()
	{
		foreach (int i in _template.RequiredFieldIndices)
		{
			if (_fields[i].IsCollect ? _nonEmptyItems[i] == 0 : _texts[i].Length == 0)
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Copies the cells of the pending record; lists are copied, so later changes to a carried list do not alter the row.
	/// </summary>
	private FieldValue[] Snapshot()
	{
		FieldValue[] values = new FieldValue[_fields.Length];
		for (int i = 0; i < values.Length; i++)
		{
			List<string>? list = _lists[i];
			values[i] = list is null ? FieldValue.FromText(_texts[i]) : FieldValue.FromOwnedItems(list.ToArray());
		}

		return values;
	}

	private void ClearCells(bool includeCarried)
	{
		for (int i = 0; i < _fields.Length; i++)
		{
			FieldDefinition field = _fields[i];
			if (field.IsCarry && !includeCarried)
			{
				continue;
			}

			if (field.IsCollect)
			{
				_lists[i]!.Clear();
				_nonEmptyItems[i] = 0;
			}
			else
			{
				_texts[i] = string.Empty;
			}
		}
	}

	/// <summary>
	/// Records the failure of the run.
	/// </summary>
	/// <param name="diagnostic">The error diagnostic.</param>
	/// <param name="ruleLine">The template line of the rule that caused it, or <c>0</c> when no rule did.</param>
	private void Fail(Diagnostic diagnostic, int ruleLine = 0)
	{
		_failure = diagnostic;
		_failureRuleLine = ruleLine;
	}

	/// <summary>
	/// Applies the end-of-input handling and builds the result.
	/// </summary>
	private ExtractResult Complete()
	{
		if (_failure is null && _end != EndKind.Stop && _template.AtEnd == AtEndBehavior.Emit)
		{
			_ = Emit(0);
		}

		return BuildResult();
	}

	private ExtractResult BuildResult()
	{
		ExtractStatistics statistics = new(_linesRead, _linesUnmatched, _ruleMatches, _recordsEmitted, _recordsSuppressed);
		if (_failure is null)
		{
			ApplyDefaults();
		}

		ReadOnlyCollection<Diagnostic>? typedWarnings = _failure is null ? ConvertTypedCells() : null;

		// The templates of a set share a recorder, and the set itself reports what it holds.
		Recorder? own = _recorder is { IsShared: false } ? _recorder : null;
		if (_failure is { } failure)
		{
			return new ExtractResult(_template.FieldIndex, _noRecords, Array.AsReadOnly([failure]), statistics)
			{
				FailureRuleLine = _failureRuleLine,
				MatchedNonBlankLine = _matchedNonBlankLine,
				Trace = own?.ToTrace(),
				Drift = own?.ToDrift(),
			};
		}

		ExtractRecord[] records = new ExtractRecord[_rows.Count];
		for (int i = 0; i < records.Length; i++)
		{
			records[i] = new ExtractRecord(_template.FieldIndex, _rows[i]);
		}

		// A record holds content only after a rule has fired, so a typed warning and TX1010 never apply to the same run.
		ReadOnlyCollection<Diagnostic> diagnostics = typedWarnings
			?? (_linesRead > 0 && _ruleMatches == 0 ? Array.AsReadOnly([DiagnosticFactory.NoRuleMatched(_linesRead)]) : _noDiagnostics);
		return new ExtractResult(_template.FieldIndex, Array.AsReadOnly(records), diagnostics, statistics)
		{
			MatchedNonBlankLine = _matchedNonBlankLine,
			Trace = own?.ToTrace(),
			Drift = own?.ToDrift(),
		};
	}

	/// <summary>
	/// Gives every empty cell of a field with a default its default text. The rows hold single texts for such a field, because a
	/// default cannot be combined with a list.
	/// </summary>
	private void ApplyDefaults()
	{
		int[] defaulted = _template.DefaultedFieldIndices;
		if (defaulted.Length == 0)
		{
			return;
		}

		FieldValue[] values = new FieldValue[defaulted.Length];
		for (int d = 0; d < defaulted.Length; d++)
		{
			values[d] = FieldValue.FromText(_fields[defaulted[d]].Default!);
		}

		foreach (FieldValue[] row in _rows)
		{
			for (int d = 0; d < defaulted.Length; d++)
			{
				if (row[defaulted[d]].Text.Length == 0)
				{
					row[defaulted[d]] = values[d];
				}
			}
		}
	}

	/// <summary>
	/// Gives each non-empty cell of a typed field its typed form, now that the text of every cell is final.
	/// </summary>
	/// <returns>
	/// The <c>TX1101</c> warnings, one per typed field with a text that is not valid, in field order; <see langword="null"/> when
	/// there is none, when the template has no typed field, or when a strict extraction failed (<see cref="_failure"/> is then set).
	/// </returns>
	/// <remarks>
	/// <para>
	/// The conversion looks at the text of the cell only, so content, emptiness, <c>required</c>, <c>carry</c> and <c>backfill</c> were
	/// decided before and are not changed by it. A text that is not valid stays a text. A repeated text (a carried or a back-filled cell)
	/// is converted once and the immutable typed form is shared by the rows.
	/// </para>
	/// </remarks>
	private ReadOnlyCollection<Diagnostic>? ConvertTypedCells()
	{
		int[] typed = _template.TypedFieldIndices;
		if (typed.Length == 0)
		{
			return null;
		}

		long[] invalidCount = new long[typed.Length];
		int[] firstRecord = new int[typed.Length];
		string?[] lastText = new string?[typed.Length];
		TypedCell?[] lastCell = new TypedCell?[typed.Length];
		for (int record = 0; record < _rows.Count; record++)
		{
			FieldValue[] row = _rows[record];
			for (int t = 0; t < typed.Length; t++)
			{
				int fieldIndex = typed[t];
				string text = row[fieldIndex].Text;
				if (text.Length == 0)
				{
					continue;
				}

				if (!string.Equals(text, lastText[t], StringComparison.Ordinal))
				{
					lastText[t] = text;
					lastCell[t] = TypeConversion.Convert(_fields[fieldIndex].Type, text, _template.FormatVersion);
				}

				if (lastCell[t] is { } cell)
				{
					row[fieldIndex] = FieldValue.FromTypedCell(cell);
					continue;
				}

				if (_strictTypes)
				{
					FieldDefinition rejected = _fields[fieldIndex];
					Fail(DiagnosticFactory.TypedValueRejected(record + 1L, FieldTypeWords.GetWord(rejected.Type), rejected.Name));
					return null;
				}

				if (invalidCount[t]++ == 0)
				{
					firstRecord[t] = record + 1;
				}
			}
		}

		List<Diagnostic>? warnings = null;
		for (int t = 0; t < typed.Length; t++)
		{
			if (invalidCount[t] > 0)
			{
				FieldDefinition field = _fields[typed[t]];
				(warnings ??= []).Add(DiagnosticFactory.InvalidTypedValue(field.Name, invalidCount[t], firstRecord[t], FieldTypeWords.GetWord(field.Type)));
			}
		}

		return warnings is null ? null : Array.AsReadOnly(warnings.ToArray());
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;
using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract.Running;

/// <summary>
/// One run of a template over one input: the line-by-line state machine with its cells, rows and counters.
/// </summary>
/// <remarks>
/// <para>
/// Concurrency (specification section 8, thread safety): a run never writes to the compiled template or to the
/// extraction options. The only thing it can cause in the template is the lazy, race-safe building of a rule screen,
/// which the rule itself guards. What a run does own, and nobody else can reach, is everything that changes while lines
/// are processed: the cells, the collected lists, the emitted rows with their back-fill bookkeeping, the counters and the
/// failure. One thread drives a run from the first line to the result, so any number of runs can share one template at the
/// same time.
/// </para>
/// <para>
/// The string, reader and asynchronous reader entry points only feed lines to <see cref="ProcessLine"/>, so the machine
/// exists once. The procedure follows the specification: split lines, test the rules of the current state in order,
/// assign the captures, perform the record action, then the flow action, and finally apply the end-of-input handling.
/// A reader is split by a <see cref="BoundedLineSource"/>, which also counts it against the input limit and refuses a line
/// over a limit, as a rule without reading it to its end.
/// </para>
/// <para>
/// A run fails closed: the first failure (an <c>abort</c> rule, a limit or a match timeout) stops the run, and the
/// result then holds that one error diagnostic and no records.
/// </para>
/// <para>
/// Typed fields (the <c>as</c> option of a template of format version 2 or later) cost nothing while lines are processed: the cells
/// stay texts until the result is built. Then, only when the template has a typed field, each non-empty cell of such a field gets
/// its typed form; a text that is not valid stays a text and is reported once per field, or fails the run when the options are
/// strict.
/// </para>
/// <para>
/// Defaults (the <c>default</c> option of a format version 3 template) are applied when the result is built as well, before the
/// typed conversion: every emitted row whose cell for such a field is empty gets the text of the default. They take no part in the
/// content or the requirements of a record, in carrying or in back-filling, and a failed run gets none.
/// </para>
/// <para>
/// What the options ask to record besides the records (the trace and the drift signals) is kept by a <see cref="Recorder"/>,
/// which a run does not have when nothing was asked for: such a run pays only null tests, one for each line it examines, one for
/// each rule that fires and one more for each line that no rule matched.
/// </para>
/// </remarks>
internal sealed partial class ExtractionRun
{
	/// <summary>
	/// The number of lines between two observations of the cancellation token.
	/// </summary>
	private const int CANCELLATION_INTERVAL = 64;

	private static readonly ReadOnlyCollection<ExtractRecord> _noRecords = Array.AsReadOnly<ExtractRecord>([]);

	private static readonly ReadOnlyCollection<Diagnostic> _noDiagnostics = Array.AsReadOnly<Diagnostic>([]);

	private readonly TextExtractTemplate _template;
	private readonly FieldDefinition[] _fields;
	private readonly ExtractLimits _limits;
	private readonly bool _strictTypes;
	private readonly CancellationToken _cancellationToken;
	private readonly Recorder? _recorder;
	private readonly string[] _texts;
	private readonly List<string>?[] _lists;
	private readonly int[] _nonEmptyItems;
	private readonly List<FieldValue[]> _rows = [];

	/// <summary>
	/// The positions of the <c>backfill</c> fields; empty when the template has none.
	/// </summary>
	private readonly int[] _backfillFields;

	/// <summary>
	/// Per field position, for a <c>backfill</c> field only: the indices in <see cref="_rows"/> of the emitted rows whose
	/// cell for that field is still empty, oldest first. Every other entry is <see langword="null"/>.
	/// </summary>
	private readonly List<int>?[] _emptyBackfillRows;

	private int _currentState;
	private int _lineNumber;
	private long _linesRead;
	private long _linesUnmatched;
	private long _ruleMatches;
	private bool _matchedNonBlankLine;
	private long _recordsEmitted;
	private long _recordsSuppressed;
	private EndKind _end;
	private Diagnostic? _failure;
	private int _failureRuleLine;

	private ExtractionRun(TextExtractTemplate template, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken)
	{
		_template = template;
		_fields = template.FieldTable;
		_limits = options.Limits;
		_strictTypes = options.StrictTypes;
		_cancellationToken = cancellationToken;
		_recorder = recorder;

		_texts = new string[_fields.Length];
		_lists = new List<string>?[_fields.Length];
		_nonEmptyItems = new int[_fields.Length];
		_emptyBackfillRows = new List<int>?[_fields.Length];
		List<int> backfillFields = [];
		for (int i = 0; i < _fields.Length; i++)
		{
			if (_fields[i].IsCollect)
			{
				_lists[i] = [];
			}
			else
			{
				_texts[i] = string.Empty;
			}

			if (_fields[i].IsBackfill && !_fields[i].IsCollect)
			{
				backfillFields.Add(i);
				_emptyBackfillRows[i] = [];
			}
		}

		_backfillFields = backfillFields.ToArray();
	}

	/// <summary>
	/// Gets a value indicating whether the text holds the lines of a reader up to one over the line limit, which is not in it.
	/// </summary>
	private bool IsCutShort { get; init; }

	/// <summary>
	/// How reading ended when it did not run to the end of the lines.
	/// </summary>
	private enum EndKind
	{
		/// <summary>
		/// Reading ran to the end of the lines, or has not ended yet.
		/// </summary>
		None = 0,

		/// <summary>
		/// A <c>stop</c> rule ended reading: the pending record is dropped and <c>at-end</c> is not consulted.
		/// </summary>
		Stop = 1,

		/// <summary>
		/// A <c>finish</c> rule ended reading: the end-of-input handling runs as if the lines had ended there.
		/// </summary>
		Finish = 2,
	}

	/// <summary>
	/// Examines one line against the rules of the current state.
	/// </summary>
	/// <param name="input">The string that holds the line.</param>
	/// <param name="start">The index of the first character of the line in <paramref name="input"/>.</param>
	/// <param name="length">The number of characters of the line, terminator excluded.</param>
	/// <returns>
	/// <see langword="true"/> when reading continues; <see langword="false"/> when a rule ended reading (<c>stop</c> or
	/// <c>finish</c>) or the run failed.
	/// </returns>
	private bool ProcessLine(string input, int start, int length)
	{
		if (length > _limits.MaxLineChars)
		{
			Fail(DiagnosticFactory.LineTooLong(_lineNumber, length, _limits.MaxLineChars));
			return false;
		}

		_linesRead++;
		CompiledState state = _template.States[_currentState];
		_recorder?.BeginLine(_lineNumber, state.Name);
		CompiledRule[] rules = state.Rules;
		int testingRuleLine = 0;
		bool fired = false;
		bool keepReading = true;
		try
		{
			int index = 0;
			while (index < rules.Length)
			{
				CompiledRule rule = rules[index];
				testingRuleLine = rule.TemplateLine;
				if (!TryMatch(rule, input, start, length, out Match? match))
				{
					index++;
					continue;
				}

				fired = true;
				_ruleMatches++;
				if (!_matchedNonBlankLine)
				{
					_matchedNonBlankLine = !input.AsSpan(start, length).IsWhiteSpace();
				}

				Assign(rule, match);
				_recorder?.RecordRule(_template, _currentState, rule, match);

				if (rule.FlowAction == FlowAction.Abort)
				{
					Fail(
						DiagnosticFactory.Aborted(
							_lineNumber,
							rule.TemplateLine,
							_template.States[_currentState].Name,
							rule.AbortText,
							input.Substring(start, length)),
						rule.TemplateLine);
					return false;
				}

				if (!PerformRecordAction(rule.RecordAction))
				{
					return false;
				}

				if (rule.FlowAction == FlowAction.FallThrough)
				{
					index++;
					continue;
				}

				switch (rule.FlowAction)
				{
					case FlowAction.Goto:
						_currentState = rule.GotoStateIndex;
						break;
					case FlowAction.Stop:
						_end = EndKind.Stop;
						keepReading = false;
						break;
					case FlowAction.Finish:
						_end = EndKind.Finish;
						keepReading = false;
						break;
					default:
						break;
				}

				break;
			}
		}
		catch (RegexMatchTimeoutException)
		{
			Fail(DiagnosticFactory.MatchTimeout(_lineNumber, testingRuleLine, _template.MatchTimeout), testingRuleLine);
			return false;
		}

		if (!fired)
		{
			_linesUnmatched++;
			_recorder?.RecordUnmatched(_lineNumber);
		}

		if (_lineNumber % CANCELLATION_INTERVAL == 0)
		{
			_cancellationToken.ThrowIfCancellationRequested();
		}

		return keepReading;
	}

	/// <summary>
	/// Tests a line against a rule: the screen first, when the rule has one, then the extractor.
	/// </summary>
	/// <param name="rule">The rule to test.</param>
	/// <param name="input">The string that holds the line.</param>
	/// <param name="start">The index of the first character of the line.</param>
	/// <param name="length">The number of characters of the line.</param>
	/// <param name="match">Receives the match of the extractor when the rule matches.</param>
	/// <returns><see langword="true"/> when the rule matches the line.</returns>
	/// <exception cref="RegexMatchTimeoutException">Thrown when the screen or the extractor exceeds the match timeout.</exception>
	private static bool TryMatch(CompiledRule rule, string input, int start, int length, [NotNullWhen(true)] out Match? match)
	{
		match = null;
		Regex? screen = rule.GetScreen();
		if (screen is not null && !screen.IsMatch(input.AsSpan(start, length)))
		{
			return false;
		}

		// The substring form gives the matcher exactly the characters of the line: the anchors and look-behinds refer to it.
		Match candidate = rule.Extractor.Match(input, start, length);
		if (!candidate.Success)
		{
			return false;
		}

		match = candidate;
		return true;
	}

	/// <summary>
	/// Assigns the captures of a fired rule to the cells of the fields it references.
	/// </summary>
	/// <param name="rule">The rule that fired.</param>
	/// <param name="match">The match of its extractor.</param>
	private void Assign(CompiledRule rule, Match match)
	{
		RuleFieldReference[] references = rule.References;
		if (references.Length == 0)
		{
			return;
		}

		GroupCollection groups = match.Groups;
		foreach (RuleFieldReference reference in references)
		{
			Group group = groups[reference.GroupNumber];
			int index = reference.FieldIndex;
			FieldDefinition field = _fields[index];
			if (field.IsCollect)
			{
				if (group.Success)
				{
					AppendItem(index, group.Value);
				}
				else if (field.Placeholder is { } placeholder)
				{
					AppendItem(index, placeholder);
				}
			}
			else if (group.Success)
			{
				string text = group.Value;
				_texts[index] = text;
				if (field.IsBackfill && text.Length > 0)
				{
					BackFill(index, text);
				}
			}
			else
			{
				_texts[index] = string.Empty;
			}
		}
	}

	private void AppendItem(int fieldIndex, string item)
	{
		_lists[fieldIndex]!.Add(item);
		if (item.Length > 0)
		{
			_nonEmptyItems[fieldIndex]++;
		}
	}

	/// <summary>
	/// Gives a non-empty text to every emitted row whose cell for the field is still empty and forgets those rows.
	/// </summary>
	/// <param name="fieldIndex">The position of the <c>backfill</c> field.</param>
	/// <param name="text">The non-empty text that was assigned.</param>
	/// <remarks>
	/// The rows to fill are exactly the ones recorded by <see cref="NoteEmptyBackfillCells"/>: a row that holds a text was
	/// never recorded, and a row recorded earlier than a filled one was filled together with it.
	/// </remarks>
	private void BackFill(int fieldIndex, string text)
	{
		List<int> pending = _emptyBackfillRows[fieldIndex]!;
		if (pending.Count == 0)
		{
			return;
		}

		FieldValue value = FieldValue.FromText(text);
		foreach (int rowIndex in pending)
		{
			_rows[rowIndex][fieldIndex] = value;
		}

		pending.Clear();
	}

	/// <summary>
	/// Records the row that was just added as waiting for a text in each <c>backfill</c> field whose cell it holds empty.
	/// </summary>
	private void NoteEmptyBackfillCells()
	{
		int rowIndex = _rows.Count - 1;
		foreach (int fieldIndex in _backfillFields)
		{
			if (_texts[fieldIndex].Length == 0)
			{
				_emptyBackfillRows[fieldIndex]!.Add(rowIndex);
			}
		}
	}
}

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
internal sealed class ExtractionRun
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
	/// Extracts the records of a text.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="text">The text to split into lines and analyze.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, string text, ExtractOptions options, CancellationToken cancellationToken) =>
		Execute(template, text, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Extracts the records of a text, recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="text">The text to split into lines and analyze.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run; it holds what was recorded only when the recorder is not shared.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, string text, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunString(text);

	/// <summary>
	/// Extracts the records of the lines that a template set read from a reader before it stopped at a line over the line limit,
	/// recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="text">The lines before the line over the limit, each followed by a line feed, within both limits.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>
	/// The result of the run. A run that examines every line of the text fails with <c>TX1003</c> at the line after them; a run
	/// that a rule ends earlier is not affected.
	/// </returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult ExecuteCutShort(TextExtractTemplate template, string text, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken) { IsCutShort = true }.RunString(text);

	/// <summary>
	/// Reports a text that is known to exceed the input limit without having copied it.
	/// </summary>
	/// <param name="template">The template whose field names the result carries.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The failed result, with <c>TX1002</c> at line 0 and all statistics zero.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult ExecuteTooLarge(TextExtractTemplate template, ExtractOptions options, CancellationToken cancellationToken) =>
		ExecuteTooLarge(template, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Reports a text that is known to exceed the input limit without having copied it, recording into the given recorder.
	/// </summary>
	/// <param name="template">The template whose field names the result carries.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The failed result, with <c>TX1002</c> at line 0 and all statistics zero.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult ExecuteTooLarge(TextExtractTemplate template, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunTooLarge();

	/// <summary>
	/// Extracts the records of a reader, one line at a time.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, TextReader reader, ExtractOptions options, CancellationToken cancellationToken) =>
		Execute(template, reader, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Extracts the records of a reader, one line at a time, recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the run; it holds what was recorded only when the recorder is not shared.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TextExtractTemplate template, TextReader reader, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunReader(reader);

	/// <summary>
	/// Extracts the records of a reader, reading it asynchronously one line at a time.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe; it is also handed to the reader.</param>
	/// <returns>A task that returns the result of the run, or completes as canceled.</returns>
	internal static Task<ExtractResult> ExecuteAsync(TextExtractTemplate template, TextReader reader, ExtractOptions options, CancellationToken cancellationToken) =>
		ExecuteAsync(template, reader, options, Recorder.Create(options, isShared: false), cancellationToken);

	/// <summary>
	/// Extracts the records of a reader, reading it asynchronously one line at a time and recording into the given recorder.
	/// </summary>
	/// <param name="template">The template to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="recorder">What to record into; <see langword="null"/> records nothing.</param>
	/// <param name="cancellationToken">The token to observe; it is also handed to the reader.</param>
	/// <returns>A task that returns the result of the run, or completes as canceled.</returns>
	internal static Task<ExtractResult> ExecuteAsync(TextExtractTemplate template, TextReader reader, ExtractOptions options, Recorder? recorder, CancellationToken cancellationToken) =>
		new ExtractionRun(template, options, recorder, cancellationToken).RunReaderAsync(reader);

	private ExtractResult RunString(string text)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		if (text.Length > _limits.MaxInputChars)
		{
			Fail(DiagnosticFactory.InputTooLarge(0, _limits.MaxInputChars));
			return BuildResult();
		}

		int position = 0;
		while (position < text.Length)
		{
			int offset = text.AsSpan(position).IndexOfAny('\r', '\n');
			int length;
			int next;
			if (offset < 0)
			{
				length = text.Length - position;
				next = text.Length;
			}
			else
			{
				length = offset;
				next = position + offset + 1;
				if (text[next - 1] == '\r' && next < text.Length && text[next] == '\n')
				{
					next++;
				}
			}

			_lineNumber++;
			if (!ProcessLine(text, position, length))
			{
				break;
			}

			position = next;
		}

		// The line over the limit follows the text, so a run that reached the end of the text reaches that line.
		if (IsCutShort && _failure is null && _end == EndKind.None)
		{
			_lineNumber++;
			Fail(DiagnosticFactory.ReaderLineTooLong(_lineNumber, _limits.MaxLineChars));
		}

		return Complete();
	}

	private ExtractResult RunTooLarge()
	{
		_cancellationToken.ThrowIfCancellationRequested();
		Fail(DiagnosticFactory.InputTooLarge(0, _limits.MaxInputChars));
		return BuildResult();
	}

	private ExtractResult RunReader(TextReader reader)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		using BoundedLineSource lines = new(reader, _limits);
		BoundedLineSource.Outcome outcome = lines.Read();
		while (AcceptReaderLine(outcome, lines.Line))
		{
			outcome = lines.Read();
		}

		return Complete();
	}

	private async Task<ExtractResult> RunReaderAsync(TextReader reader)
	{
		_cancellationToken.ThrowIfCancellationRequested();
		using BoundedLineSource lines = new(reader, _limits);
		BoundedLineSource.Outcome outcome = await lines.ReadAsync(_cancellationToken).ConfigureAwait(false);
		while (AcceptReaderLine(outcome, lines.Line))
		{
			outcome = await lines.ReadAsync(_cancellationToken).ConfigureAwait(false);
		}

		return Complete();
	}

	/// <summary>
	/// Processes what a read of a reader found: a line, or the limit that refuses the next line.
	/// </summary>
	/// <param name="outcome">What the line source found.</param>
	/// <param name="line">The line, when one was found.</param>
	/// <returns><see langword="true"/> when the next line should be read.</returns>
	private bool AcceptReaderLine(BoundedLineSource.Outcome outcome, string line)
	{
		if (outcome == BoundedLineSource.Outcome.End)
		{
			return false;
		}

		_lineNumber++;
		switch (outcome)
		{
			case BoundedLineSource.Outcome.LineTooLong:
				Fail(DiagnosticFactory.ReaderLineTooLong(_lineNumber, _limits.MaxLineChars));
				return false;
			case BoundedLineSource.Outcome.InputTooLarge:
				Fail(DiagnosticFactory.InputTooLarge(_lineNumber, _limits.MaxInputChars));
				return false;
			default:
				return ProcessLine(line, 0, line.Length);
		}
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

	/// <summary>
	/// What a call records besides its records when the options ask for it: one instance for a single template, or one that the
	/// templates of a set share, so that the limits count across them.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A recorder is used by one thread, like the run that writes to it, and holds only what was asked for. Its lists are copied
	/// when the result is built, and the lists of the rules and captures of an entry are read-only views.
	/// </para>
	/// </remarks>
	internal sealed class Recorder
	{
		private static readonly ReadOnlyCollection<ExtractTraceRule> _noRules = Array.AsReadOnly<ExtractTraceRule>([]);

		/// <summary>
		/// The trace entries; <see langword="null"/> when no trace was asked for.
		/// </summary>
		private readonly List<ExtractTraceLine>? _lines;

		/// <summary>
		/// The unmatched lines; <see langword="null"/> when no drift signals were asked for.
		/// </summary>
		private readonly List<UnmatchedLine>? _unmatched;

		/// <summary>
		/// The dropped records; <see langword="null"/> when no drift signals were asked for.
		/// </summary>
		private readonly List<DroppedJoinRecord>? _dropped;

		private readonly int _maxLines;
		private readonly int _maxEntries;

		/// <summary>
		/// The rules of the entry of the current line, or <see langword="null"/> while no rule has fired for it.
		/// </summary>
		private List<ExtractTraceRule>? _rules;

		/// <summary>
		/// Whether the current line has an entry; the limit can leave it without one.
		/// </summary>
		private bool _isLineRecorded;

		private bool _isTraceTruncated;
		private bool _isDriftTruncated;
		private long _droppedCount;

		private Recorder(ExtractTraceOptions? trace, ExtractDriftOptions? drift, bool isShared)
		{
			if (trace is not null)
			{
				_lines = [];
				_maxLines = trace.MaxLines;
			}

			if (drift is not null)
			{
				_unmatched = [];
				_dropped = [];
				_maxEntries = drift.MaxEntries;
			}

			IsShared = isShared;
		}

		/// <summary>
		/// Gets a value indicating whether the templates of a set record into this instance.
		/// </summary>
		internal bool IsShared { get; }

		/// <summary>
		/// Gets or sets the template name that new entries carry; <see langword="null"/> for none.
		/// </summary>
		internal string? Source { get; set; }

		/// <summary>
		/// Gets a value indicating whether drift signals were asked for.
		/// </summary>
		internal bool CollectsDrift => _unmatched is not null;

		/// <summary>
		/// Creates the recorder that the options ask for.
		/// </summary>
		/// <param name="options">The validated extraction options.</param>
		/// <param name="isShared">Whether the templates of a set record into it.</param>
		/// <returns>The recorder, or <see langword="null"/> when the options ask for nothing to be recorded.</returns>
		internal static Recorder? Create(ExtractOptions options, bool isShared) =>
			options.Trace is null && options.Drift is null ? null : new Recorder(options.Trace, options.Drift, isShared);

		/// <summary>
		/// Opens the entry of a line that is about to be examined.
		/// </summary>
		/// <param name="lineNumber">The 1-based number of the input line.</param>
		/// <param name="state">The name of the current state.</param>
		internal void BeginLine(int lineNumber, string state)
		{
			if (_lines is null)
			{
				return;
			}

			_rules = null;
			if (_lines.Count >= _maxLines)
			{
				_isLineRecorded = false;
				_isTraceTruncated = true;
				return;
			}

			_isLineRecorded = true;
			_lines.Add(new ExtractTraceLine(lineNumber, state, _noRules, Source));
		}

		/// <summary>
		/// Adds a rule that fired to the entry of the current line.
		/// </summary>
		/// <param name="template">The template that runs.</param>
		/// <param name="stateIndex">The position of the state in which the rule fired.</param>
		/// <param name="rule">The rule that fired.</param>
		/// <param name="match">The match of its extractor.</param>
		internal void RecordRule(TextExtractTemplate template, int stateIndex, CompiledRule rule, Match match)
		{
			if (!_isLineRecorded)
			{
				return;
			}

			if (_rules is null)
			{
				_rules = [];

				// A line is recorded only when there is a trace, so the list and the entry of the current line are there.
				List<ExtractTraceLine> lines = _lines!;
				lines[^1] = lines[^1] with { Rules = _rules.AsReadOnly() };
			}

			RuleFieldReference[] references = rule.References;
			ExtractTraceCapture[] captures = new ExtractTraceCapture[references.Length];
			for (int i = 0; i < captures.Length; i++)
			{
				Group group = match.Groups[references[i].GroupNumber];
				captures[i] = new ExtractTraceCapture(template.FieldTable[references[i].FieldIndex].Name, group.Success ? group.Value : null);
			}

			int nextState = rule.FlowAction == FlowAction.Goto ? rule.GotoStateIndex : stateIndex;
			_rules.Add(new ExtractTraceRule(
				rule.TemplateLine,
				Array.AsReadOnly(captures),
				GetWord(rule.RecordAction),
				GetWord(rule.FlowAction),
				template.States[nextState].Name));
		}

		/// <summary>
		/// Records a line for which no rule fired.
		/// </summary>
		/// <param name="lineNumber">The 1-based number of the input line.</param>
		internal void RecordUnmatched(int lineNumber)
		{
			if (_unmatched is null)
			{
				return;
			}

			if (_unmatched.Count < _maxEntries)
			{
				_unmatched.Add(new UnmatchedLine(Source, lineNumber));
			}
			else
			{
				_isDriftTruncated = true;
			}
		}

		/// <summary>
		/// Records a record of a later template of a set that no output row takes; only for a recorder that <see cref="CollectsDrift"/>.
		/// </summary>
		/// <param name="recordNumber">The 1-based position of the record among the records of its template.</param>
		internal void RecordDroppedRecord(int recordNumber)
		{
			List<DroppedJoinRecord> dropped = _dropped!;
			_droppedCount++;
			if (dropped.Count < _maxEntries)
			{
				dropped.Add(new DroppedJoinRecord(Source, recordNumber));
			}
			else
			{
				_isDriftTruncated = true;
			}
		}

		/// <summary>
		/// Builds the trace of what was recorded.
		/// </summary>
		/// <returns>The trace, or <see langword="null"/> when none was asked for.</returns>
		internal ExtractTrace? ToTrace() => _lines is null ? null : new(Array.AsReadOnly(_lines.ToArray()), _isTraceTruncated);

		/// <summary>
		/// Builds the drift signals of what was recorded.
		/// </summary>
		/// <returns>The signals, or <see langword="null"/> when none were asked for.</returns>
		internal ExtractDrift? ToDrift() => _unmatched is null
			? null
			: new(Array.AsReadOnly(_unmatched.ToArray()), Array.AsReadOnly(_dropped!.ToArray()), _droppedCount, _isDriftTruncated);

		private static string GetWord(RecordAction action) => action switch
		{
			RecordAction.Emit => Keywords.EMIT,
			RecordAction.Reset => Keywords.RESET,
			RecordAction.ResetAll => Keywords.RESET_ALL,
			_ => string.Empty,
		};

		private static string GetWord(FlowAction action) => action switch
		{
			FlowAction.FallThrough => Keywords.FALL_THROUGH,
			FlowAction.Goto => Keywords.GOTO,
			FlowAction.Stop => Keywords.STOP,
			FlowAction.Finish => Keywords.FINISH,
			FlowAction.Abort => Keywords.ABORT,
			_ => string.Empty,
		};
	}
}

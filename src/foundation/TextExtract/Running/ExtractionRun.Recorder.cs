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

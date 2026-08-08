// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract.Running;

/// <summary>
/// One run of a template set over one input: the templates run in order and their records are joined on the key fields.
/// </summary>
/// <remarks>
/// <para>
/// A run owns all of its mutable state and is used by a single thread. It collects the result of each template, stops at
/// the first failure, sums the statistics of the templates that ran, gathers their diagnostics in template order with
/// the source set to the template name, and, when every template succeeded, joins the records. A set of one template is
/// that template: it streams a reader and returns the records of the template unchanged.
/// </para>
/// <para>
/// A set of two or more templates cannot read a <see cref="TextReader"/> twice, so it reads the lines of the reader first,
/// through a <see cref="BoundedLineSource"/> that splits it and counts it against the limits exactly as for a single
/// template, and keeps the lines in one buffer in which every line is followed by a line feed. A line over the input limit
/// fails the set at once; a line over the line limit ends the reading, and each template then fails at that line when it
/// reaches it.
/// </para>
/// <para>
/// The templates record into one <see cref="ExtractionRun.Recorder"/>, so that the limits of the trace and of the drift signals
/// count across them, and the set puts the name of the running template into it. The records that no output row takes are
/// found after the join, only when drift signals were asked for.
/// </para>
/// </remarks>
internal sealed class SetRun
{
	/// <summary>
	/// The number of lines between two observations of the cancellation token.
	/// </summary>
	private const int CANCELLATION_INTERVAL = 64;

	private static readonly ReadOnlyCollection<ExtractRecord> _noRecords = Array.AsReadOnly<ExtractRecord>([]);

	private readonly TemplateSet _set;
	private readonly ExtractionRun.Recorder? _recorder;
	private readonly List<ExtractResult> _results = [];
	private readonly List<Diagnostic> _diagnostics = [];

	private long _linesRead;
	private long _linesUnmatched;
	private long _ruleMatches;
	private long _recordsEmitted;
	private long _recordsSuppressed;
	private bool _failed;
	private int _failureRuleLine;

	private SetRun(TemplateSet set, ExtractOptions options)
	{
		_set = set;
		_recorder = ExtractionRun.Recorder.Create(options, isShared: true);
	}

	/// <summary>
	/// Runs the templates of a set over a text.
	/// </summary>
	/// <param name="set">The set to run.</param>
	/// <param name="text">The text to analyze.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The joined result.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TemplateSet set, string text, ExtractOptions options, CancellationToken cancellationToken) =>
		RunTemplates(set, text, isCutShort: false, options, cancellationToken);

	/// <summary>
	/// Runs the templates of a set over a span of characters.
	/// </summary>
	/// <param name="set">The set to run.</param>
	/// <param name="text">The text to analyze; it is copied into a string once for all templates.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The joined result.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TemplateSet set, ReadOnlySpan<char> text, ExtractOptions options, CancellationToken cancellationToken)
	{
		if (text.Length > options.Limits.MaxInputChars)
		{
			// The first template reports the oversized input without copying it, and its failure ends the run.
			SetRun run = new(set, options);
			_ = run.Add(ExtractionRun.ExecuteTooLarge(set.TemplateArray[0], options, run.RecorderFor(0), cancellationToken));
			return run.Build();
		}

		return Execute(set, text.ToString(), options, cancellationToken);
	}

	/// <summary>
	/// Runs the templates of a set over a reader.
	/// </summary>
	/// <param name="set">The set to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The joined result.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static ExtractResult Execute(TemplateSet set, TextReader reader, ExtractOptions options, CancellationToken cancellationToken)
	{
		if (set.TemplateArray.Length == 1)
		{
			SetRun single = new(set, options);
			_ = single.Add(ExtractionRun.Execute(set.TemplateArray[0], reader, options, single.RecorderFor(0), cancellationToken));
			return single.Build();
		}

		cancellationToken.ThrowIfCancellationRequested();
		using BoundedLineSource lines = new(reader, options.Limits);
		StringBuilder buffer = new();
		int lineNumber = 0;
		BoundedLineSource.Outcome outcome = lines.Read();
		while (outcome == BoundedLineSource.Outcome.Line)
		{
			lineNumber++;
			_ = buffer.Append(lines.Line).Append('\n');
			if (lineNumber % CANCELLATION_INTERVAL == 0)
			{
				cancellationToken.ThrowIfCancellationRequested();
			}

			outcome = lines.Read();
		}

		return RunBuffered(set, buffer, lineNumber, outcome, options, cancellationToken);
	}

	/// <summary>
	/// Runs the templates of a set over a reader, reading it asynchronously.
	/// </summary>
	/// <param name="set">The set to run.</param>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe; it is also handed to the reader.</param>
	/// <returns>A task that returns the joined result, or completes as canceled.</returns>
	internal static async Task<ExtractResult> ExecuteAsync(TemplateSet set, TextReader reader, ExtractOptions options, CancellationToken cancellationToken)
	{
		if (set.TemplateArray.Length == 1)
		{
			SetRun single = new(set, options);
			_ = single.Add(await ExtractionRun.ExecuteAsync(set.TemplateArray[0], reader, options, single.RecorderFor(0), cancellationToken).ConfigureAwait(false));
			return single.Build();
		}

		cancellationToken.ThrowIfCancellationRequested();
		using BoundedLineSource lines = new(reader, options.Limits);
		StringBuilder buffer = new();
		int lineNumber = 0;
		BoundedLineSource.Outcome outcome = await lines.ReadAsync(cancellationToken).ConfigureAwait(false);
		while (outcome == BoundedLineSource.Outcome.Line)
		{
			lineNumber++;
			_ = buffer.Append(lines.Line).Append('\n');
			if (lineNumber % CANCELLATION_INTERVAL == 0)
			{
				cancellationToken.ThrowIfCancellationRequested();
			}

			outcome = await lines.ReadAsync(cancellationToken).ConfigureAwait(false);
		}

		return RunBuffered(set, buffer, lineNumber, outcome, options, cancellationToken);
	}

	/// <summary>
	/// Runs the templates over a text one after the other, stopping at the first failure, and joins their records.
	/// </summary>
	/// <param name="set">The set to run.</param>
	/// <param name="text">The text to analyze.</param>
	/// <param name="isCutShort">Whether the text is what a reader held before a line over the line limit.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The joined result.</returns>
	private static ExtractResult RunTemplates(TemplateSet set, string text, bool isCutShort, ExtractOptions options, CancellationToken cancellationToken)
	{
		SetRun run = new(set, options);
		for (int i = 0; i < set.TemplateArray.Length; i++)
		{
			TextExtractTemplate template = set.TemplateArray[i];
			ExtractionRun.Recorder? recorder = run.RecorderFor(i);
			ExtractResult result = isCutShort
				? ExtractionRun.ExecuteCutShort(template, text, options, recorder, cancellationToken)
				: ExtractionRun.Execute(template, text, options, recorder, cancellationToken);
			if (!run.Add(result))
			{
				break;
			}
		}

		return run.Build();
	}

	/// <summary>
	/// Finishes a set of several templates after it read its reader.
	/// </summary>
	/// <param name="set">The set to run.</param>
	/// <param name="buffer">The lines read, each followed by a line feed.</param>
	/// <param name="linesBuffered">The number of lines in the buffer.</param>
	/// <param name="outcome">Why the reading ended.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The result of the set.</returns>
	private static ExtractResult RunBuffered(TemplateSet set, StringBuilder buffer, int linesBuffered, BoundedLineSource.Outcome outcome, ExtractOptions options, CancellationToken cancellationToken) =>
		outcome == BoundedLineSource.Outcome.InputTooLarge
			? BuildInputTooLarge(set, options, linesBuffered + 1)
			: RunTemplates(set, buffer.ToString(), outcome == BoundedLineSource.Outcome.LineTooLong, options, cancellationToken);

	/// <summary>
	/// Builds the result of a set whose reader exceeded the input limit before any template ran.
	/// </summary>
	private static ExtractResult BuildInputTooLarge(TemplateSet set, ExtractOptions options, int line)
	{
		// No template ran, so what was asked for is there and holds nothing.
		ExtractionRun.Recorder? recorder = ExtractionRun.Recorder.Create(options, isShared: true);
		return new ExtractResult(set.Layout.Columns, _noRecords, Array.AsReadOnly([DiagnosticFactory.InputTooLarge(line, options.Limits.MaxInputChars)]), default)
		{
			Trace = recorder?.ToTrace(),
			Drift = recorder?.ToDrift(),
		};
	}

	/// <summary>
	/// Gets the recorder for a template, with the name of that template as the source of what it records.
	/// </summary>
	/// <param name="index">The zero-based position of the template.</param>
	/// <returns>The recorder, or <see langword="null"/> when nothing is recorded.</returns>
	private ExtractionRun.Recorder? RecorderFor(int index)
	{
		if (_recorder is not null)
		{
			_recorder.Source = _set.SourceOf(index);
		}

		return _recorder;
	}

	/// <summary>
	/// Records the result of the next template: its diagnostics with the template name as source, and its statistics.
	/// </summary>
	/// <param name="result">The result of the template.</param>
	/// <returns><see langword="true"/> when the template succeeded and the next one should run.</returns>
	private bool Add(ExtractResult result)
	{
		int index = _results.Count;
		_results.Add(result);
		_diagnostics.AddRange(DiagnosticSources.Stamp(result.Diagnostics, _set.SourceOf(index)));
		_linesRead += result.Statistics.LinesRead;
		_linesUnmatched += result.Statistics.LinesUnmatched;
		_ruleMatches += result.Statistics.RuleMatches;
		_recordsEmitted += result.Statistics.RecordsEmitted;
		_recordsSuppressed += result.Statistics.RecordsSuppressed;
		if (result.Succeeded)
		{
			return true;
		}

		_failed = true;
		_failureRuleLine = result.FailureRuleLine;
		return false;
	}

	private ExtractResult Build()
	{
		ExtractStatistics statistics = new(_linesRead, _linesUnmatched, _ruleMatches, _recordsEmitted, _recordsSuppressed);
		ReadOnlyCollection<Diagnostic> diagnostics = Array.AsReadOnly(_diagnostics.ToArray());
		SetLayout layout = _set.Layout;

		// The first template provides the rows, so it alone says whether the output holds text that the set reads.
		bool matchedNonBlankLine = _results[0].MatchedNonBlankLine;
		if (_failed)
		{
			return new ExtractResult(layout.Columns, _noRecords, diagnostics, statistics)
			{
				FailureRuleLine = _failureRuleLine,
				MatchedNonBlankLine = matchedNonBlankLine,
				Trace = _recorder?.ToTrace(),
				Drift = _recorder?.ToDrift(),
			};
		}

		IReadOnlyList<ExtractRecord> records = layout.Joins.Length == 0 ? _results[0].Records : Join();
		if (_recorder is { CollectsDrift: true } recorder && _set.TemplateArray.Length > 1)
		{
			CollectDroppedRecords(recorder);
		}

		return new ExtractResult(layout.Columns, records, diagnostics, statistics)
		{
			MatchedNonBlankLine = matchedNonBlankLine,
			Trace = _recorder?.ToTrace(),
			Drift = _recorder?.ToDrift(),
		};
	}

	/// <summary>
	/// Records the records of the later templates that no output row takes: those whose key no base row has, and those that come
	/// after an earlier record of the same template with the same key.
	/// </summary>
	/// <param name="recorder">The recorder of the set.</param>
	private void CollectDroppedRecords(ExtractionRun.Recorder recorder)
	{
		HashSet<string[]> baseKeys = new(KeyTupleComparer.Instance);
		foreach (ExtractRecord record in _results[0].Records)
		{
			_ = baseKeys.Add(ReadKey(record, _set.Layout.BaseKeyIndices));
		}

		for (int t = 1; t < _results.Count; t++)
		{
			recorder.Source = _set.SourceOf(t);
			int[] keyIndices = FindKeyIndices(t);
			HashSet<string[]> taken = new(KeyTupleComparer.Instance);
			IReadOnlyList<ExtractRecord> records = _results[t].Records;
			for (int r = 0; r < records.Count; r++)
			{
				string[] key = ReadKey(records[r], keyIndices);
				if (!baseKeys.Contains(key) || !taken.Add(key))
				{
					recorder.RecordDroppedRecord(r + 1);
				}
			}
		}
	}

	/// <summary>
	/// Finds the positions, in a later template, of the key fields in the order of the key fields of the first template.
	/// </summary>
	/// <param name="templateIndex">The zero-based position of the later template.</param>
	/// <returns>One position per key field.</returns>
	/// <remarks>
	/// <para>
	/// The layout of the set holds the same positions only when a later template adds a column, and the records of a set whose later
	/// templates add none are still taken or not taken by their keys.
	/// </para>
	/// </remarks>
	private int[] FindKeyIndices(int templateIndex)
	{
		FieldDefinition[] baseFields = _set.TemplateArray[0].FieldTable;
		FieldDefinition[] fields = _set.TemplateArray[templateIndex].FieldTable;
		int[] baseKeyIndices = _set.Layout.BaseKeyIndices;
		int[] indices = new int[baseKeyIndices.Length];
		for (int i = 0; i < indices.Length; i++)
		{
			string name = baseFields[baseKeyIndices[i]].Name;
			indices[i] = Array.FindIndex(fields, field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase));
		}

		return indices;
	}

	/// <summary>
	/// Joins the records of the later templates to the rows of the first template.
	/// </summary>
	/// <returns>One record per row of the first template, in order, with all columns of the set.</returns>
	private ReadOnlyCollection<ExtractRecord> Join()
	{
		SetLayout layout = _set.Layout;
		TemplateJoin[] joins = layout.Joins;
		Dictionary<string[], ExtractRecord>[] partners = new Dictionary<string[], ExtractRecord>[joins.Length];
		for (int j = 0; j < joins.Length; j++)
		{
			Dictionary<string[], ExtractRecord> index = new(KeyTupleComparer.Instance);
			foreach (ExtractRecord record in _results[j + 1].Records)
			{
				// The first record with a key tuple is the partner.
				_ = index.TryAdd(ReadKey(record, joins[j].KeyIndices), record);
			}

			partners[j] = index;
		}

		IReadOnlyList<ExtractRecord> baseRecords = _results[0].Records;
		int width = layout.Columns.Names.Count;
		ExtractRecord[] rows = new ExtractRecord[baseRecords.Count];
		for (int r = 0; r < rows.Length; r++)
		{
			ExtractRecord baseRecord = baseRecords[r];
			FieldValue[] values = new FieldValue[width];
			for (int c = 0; c < baseRecord.Count; c++)
			{
				values[c] = baseRecord[c];
			}

			string[] key = ReadKey(baseRecord, layout.BaseKeyIndices);
			for (int j = 0; j < joins.Length; j++)
			{
				// A row without a partner keeps the empty text in the new columns, whatever the type of the column.
				if (!partners[j].TryGetValue(key, out ExtractRecord? partner))
				{
					continue;
				}

				TemplateJoin join = joins[j];
				for (int c = 0; c < join.SourceIndices.Length; c++)
				{
					values[join.FirstColumn + c] = partner[join.SourceIndices[c]];
				}
			}

			rows[r] = new ExtractRecord(layout.Columns, values);
		}

		return Array.AsReadOnly(rows);
	}

	/// <summary>
	/// Reads the key tuple of a record: the texts of its key fields.
	/// </summary>
	private static string[] ReadKey(ExtractRecord record, int[] keyIndices)
	{
		string[] key = new string[keyIndices.Length];
		for (int i = 0; i < key.Length; i++)
		{
			key[i] = record[keyIndices[i]].Text;
		}

		return key;
	}
}

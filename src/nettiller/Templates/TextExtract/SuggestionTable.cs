// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Plans a template for the table of one or more samples: one record for each row of the table.
/// </summary>
/// <remarks>
/// <para>
/// Two readings of a table are made. The reading by words takes a run of adjacent lines with the same number of words, at least two and at most sixty-four. The longest run of all samples decides the number of columns; of two
/// runs of the same length the one with more columns wins, and of two of the same width the earlier one. A run opens with its header when its first line reads like names and a later line of the run has a digit, or when every
/// word of its first line has a letter and a plain number stands in every line below a word that has a digit (<c>5min</c> over <c>0.50</c> and <c>1.00</c>); otherwise the header is the line above the run (above one separator
/// line when there is one) when that line reads like names and its words, or its phrases split at gaps of two spaces or more, number the columns. Without a header the columns are called <c>COLUMN_1</c>, <c>COLUMN_2</c>, and so
/// on, and a longest run of one line is not a table. When the longest run has no header, the header is the first one that another sample, in the order of the samples, has over a run of that width. With a header, a sample that does
/// not hold the header line has no row.
/// </para>
/// <para>
/// With a header the template has two states: the first waits for the header line and goes to the second, which skips the header when it comes again and takes every later line that has that number of words and
/// is not a header, so that text above the table which happens to have as many words is not a row. Without a header one state takes every line of that width. Each column of this reading is one word, so a cell with a space in
/// it, or a cell that is empty, shifts the cells of its line and the line is not a row.
/// </para>
/// <para>
/// The reading by position takes the columns from the gaps of a header line, so that a cell may hold several words or nothing. A header line reads like names, holds no tab, at least two and at most a hundred and twenty-eight
/// words, and at least one gap of two spaces or more; the first line below it (separator lines and blank lines aside) is a row. A column starts at every word that follows such a gap, and at a word that follows a single space
/// when every row of the wide columns has white space before it and one of them starts a value there. A row has white space before each column, a value in a column after the first starts exactly where the column starts, and at
/// least two of its cells are not empty; lines that hold a key, a separator sign and a value are not rows. Up to eight header lines are tried and a table has at most forty columns. The header whose block, from its first row to the next
/// blank line, holds the most rows wins, so that a small table does not take the rows of a larger one that follows it; of two equal ones the earlier wins. A line of the block of an earlier header is not tried as a header. The template
/// then takes every row below the chosen header.
/// </para>
/// <para>
/// The reading by position replaces the reading by words only when one of its rows has a cell with several words or an empty cell, and the reading by words also fails: it finds no table; or it explains no more rows and either has
/// no header, leaves one of those rows out, or one of those rows has an empty cell. Otherwise the reading by words stands.
/// </para>
/// <para>
/// The records that the plan expects of a sample are the rows that it chose of it, or none: a line that lies between the header (the first row of a table without one) and the last row and is text without being a row, such as one
/// of those shifted lines, must not pass unnoticed, so a sample with such a line expects no record and the check of the suggestion never claims it. The check compares the records with the rows cell by cell, because a rule can
/// take another line than the ones that were chosen. Text after the last row is not part of the table, and neither is prose above the header. A line above the header that has the shape
/// of a row and looks like data would be lost without a word, so a sample with such a line expects no record either. A line looks like data when at least half of its cells are like the rows' cells of their column: the value
/// that a row has there, or a value with a digit where every value of the column has one. In the reading by words, the header is borrowed when a run as long and as wide as the longest one has no header over it; a sample that
/// holds the header over none of its runs of that width then counts its own line of the header's words, which may be data that the template drops, and every line with the shape of a row above it. A real header that its sample
/// does not show to be one, such as one over rows without a digit, cannot be told from such a line, so that sample is not claimed either.
/// </para>
/// <para>
/// Whether or not the header is borrowed, every line of the header's words, also a repeated or a last one, has to be shown to be a header in its sample: rows follow it, blank lines and separator lines aside and up to the next
/// such line, and a separator stands right under it or the rows make it a header as they do at the start of a run. A sample with a line that is not is not claimed, because that line, which the template drops, may be data. In the
/// reading by position, where the columns themselves are a sign of the header, this holds only when some line of some sample is shown; otherwise the columns are all there is to go by.
/// </para>
/// </remarks>
internal static class SuggestionTable
{
	private const int MIN_COLUMNS = 2;
	private const int MAX_COLUMNS = 64;
	private const int MAX_POSITION_COLUMNS = 40;
	private const int MAX_HEADER_WORDS = 128;
	private const int MAX_HEADERS_TRIED = 8;
	private const int MIN_FILLED_CELLS = 2;
	private const int COLUMN_GAP = 2;

	/// <summary>Plans a template for the table of the samples.</summary>
	/// <param name="samples">The lines of each sample, in the order of the samples; there is at least one sample.</param>
	/// <returns>The plan, or <see langword="null"/> when the samples hold no table.</returns>
	internal static SuggestionPlan? TryPlan(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		ArgumentNullException.ThrowIfNull(samples);

		WordTable? words = TryWordTable(samples);
		PositionTable? positions = TryPositionTable(samples);
		if (positions is not null && Prefers(positions, words))
		{
			return PlanPositions(positions, samples);
		}

		return words is null ? null : PlanWords(words, samples);
	}

	private static WordTable? TryWordTable(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		Run? longest = null;
		int home = 0;
		for (int sample = 0; sample < samples.Count; sample++)
		{
			if (FindLongestRun(samples[sample]) is { } candidate && (longest is not { } current || IsBetter(candidate, current)))
			{
				longest = candidate;
				home = sample;
			}
		}

		if (longest is not { } run)
		{
			return null;
		}

		(int headerSample, Header? header) = FindHeaderOfWidth(samples, home, run);
		if (header is null && run.Count < 2)
		{
			return null;
		}

		int[] firstLines = new int[samples.Count];
		List<SuggestionLine>[] rows = new List<SuggestionLine>[samples.Count];
		for (int sample = 0; sample < samples.Count; sample++)
		{
			if (header is not null)
			{
				firstLines[sample] = sample == headerSample ? header.Line.Index + 1 : AfterHeader(samples[sample], header.Line);
			}

			rows[sample] = [.. samples[sample].Skip(firstLines[sample]).Where(line => IsRow(line, run.Width) && (header is null || !IsSameWords(line, header.Line)))];
		}

		if (rows.Sum(static found => found.Count) == 0)
		{
			return null;
		}

		bool[] passesOverRows = new bool[samples.Count];
		if (header is not null)
		{
			(HashSet<string> Values, bool Numeric)[] columns = Summarize([.. rows.SelectMany(static found => found).Select(static row => row.Tokens)], run.Width);
			// Asked of every run that is as long and as wide as the longest, not of the one that came first, so that the order of the samples does not decide the answer.
			bool headless = samples.Any(lines => FindLongestRun(lines) is { } candidate && !IsBetter(run, candidate) && FindHeader(lines, candidate) is null);
			for (int sample = 0; sample < samples.Count; sample++)
			{
				// A header borrowed from another sample may be a data line here, which the template drops: that line and any row above it would be lost. Above a sample's own header prose may stand, but a line that looks like data would be lost as well.
				bool borrowed = headless && !HoldsHeader(samples[sample], run.Width, header.Line);
				passesOverRows[sample] = samples[sample]
					.Take(borrowed ? firstLines[sample] : firstLines[sample] - 1)
					.Any(line => IsRow(line, run.Width) && (borrowed || (!IsSameWords(line, header.Line) && LooksLikeData(line.Tokens, columns))));
			}
		}

		return new WordTable(run.Width, header, firstLines, passesOverRows, rows);
	}

	private static PositionTable? TryPositionTable(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		PositionTable? best = null;
		int bestBlock = -1;
		HashSet<string> tried = new(StringComparer.Ordinal);
		HashSet<SuggestionLine> taken = [];
		for (int sample = 0; sample < samples.Count && tried.Count < MAX_HEADERS_TRIED; sample++)
		{
			for (int index = 0; index < samples[sample].Count && tried.Count < MAX_HEADERS_TRIED; index++)
			{
				SuggestionLine line = samples[sample][index];
				// A row of the block of an earlier header is a row, however much it reads like a header.
				if (!IsPositionHeader(line) || taken.Contains(line) || !tried.Add(line.Text) || MeasurePositions(samples, sample, line) is not { } table)
				{
					continue;
				}

				List<SuggestionLine> block = BlockRows(samples, table);
				taken.UnionWith(block);
				if (block.Count > bestBlock)
				{
					best = table;
					bestBlock = block.Count;
				}
			}
		}

		return best;
	}

	private static bool IsPositionHeader(SuggestionLine line)
	{
		if (!SuggestionLines.IsLabelLine(line) || line.Text.Contains('\t', StringComparison.Ordinal) || line.Tokens.Count is < MIN_COLUMNS or > MAX_HEADER_WORDS)
		{
			return false;
		}

		return SuggestionLines.Words(line.Text).Skip(1).Any(static word => word.Gap >= COLUMN_GAP);
	}

	private static PositionTable? MeasurePositions(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples, int home, SuggestionLine header)
	{
		List<(int Start, int Gap)> words = SuggestionLines.Words(header.Text);
		int[] wide = [.. words.Skip(1).Where(static word => word.Gap >= COLUMN_GAP).Select(static word => word.Start)];

		SuggestionLine? first = samples[home].Skip(header.Index + 1).FirstOrDefault(static line => line.Kind is not (SuggestionLine.LineKind.Blank or SuggestionLine.LineKind.Separator));
		if (first is null || !IsPositionRow(first, header, wide))
		{
			return null;
		}

		int[] firstLines = new int[samples.Count];
		for (int sample = 0; sample < samples.Count; sample++)
		{
			firstLines[sample] = sample == home ? header.Index + 1 : AfterHeader(samples[sample], header);
		}

		List<SuggestionLine> anchored = [.. samples.SelectMany((lines, sample) => lines.Skip(firstLines[sample])).Where(line => IsPositionRow(line, header, wide))];
		IEnumerable<int> narrow = words
			.Skip(1)
			.Where(word => word.Gap < COLUMN_GAP && anchored.TrueForAll(line => IsClearBefore(line.Text, word.Start)) && anchored.Exists(line => StartsValueAt(line.Text, word.Start)))
			.Select(static word => word.Start);
		int[] starts = [.. wide.Concat(narrow).Order()];
		if (starts.Length >= MAX_POSITION_COLUMNS)
		{
			return null;
		}

		List<SuggestionLine>[] rows = new List<SuggestionLine>[samples.Count];
		for (int sample = 0; sample < samples.Count; sample++)
		{
			rows[sample] = [.. samples[sample].Skip(firstLines[sample]).Where(line => IsPositionRow(line, header, starts))];
		}

		return rows.Sum(static found => found.Count) == 0 ? null : new PositionTable(header, starts, firstLines, rows);
	}

	// The rows of a table of positions that no blank line separates from its first row, of all samples.
	private static List<SuggestionLine> BlockRows(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples, PositionTable table)
	{
		List<SuggestionLine> block = [];
		for (int sample = 0; sample < samples.Count; sample++)
		{
			List<SuggestionLine> rows = table.Rows[sample];
			if (rows.Count == 0)
			{
				continue;
			}

			int end = samples[sample].Skip(rows[0].Index).FirstOrDefault(static line => line.Kind == SuggestionLine.LineKind.Blank)?.Index ?? samples[sample].Count;
			block.AddRange(rows.Where(row => row.Index < end));
		}

		return block;
	}

	// A line is a row of a table of positions when every column after the first is preceded by white space and its value, if it has one, starts where the column starts.
	private static bool IsPositionRow(SuggestionLine line, SuggestionLine header, int[] starts)
	{
		if (line.Kind != SuggestionLine.LineKind.Other || line.Text.Contains('\t', StringComparison.Ordinal) || IsSameWords(line, header))
		{
			return false;
		}

		string text = line.Text;
		int filled = 0;
		for (int column = 0; column <= starts.Length; column++)
		{
			int begin = column == 0 ? 0 : starts[column - 1];
			if (begin > text.Length)
			{
				break;
			}

			if (column > 0 && !char.IsWhiteSpace(text[begin - 1]))
			{
				return false;
			}

			ReadOnlySpan<char> cell = CellAt(text, starts, column);
			if (!cell.IsWhiteSpace())
			{
				if (column > 0 && char.IsWhiteSpace(cell[0]))
				{
					return false;
				}

				filled++;
			}
		}

		return filled >= MIN_FILLED_CELLS;
	}

	private static ReadOnlySpan<char> CellAt(string text, int[] starts, int column)
	{
		int begin = Math.Min(column == 0 ? 0 : starts[column - 1], text.Length);
		int end = column == starts.Length ? text.Length : Math.Min(starts[column], text.Length);
		return text.AsSpan(begin, end - begin);
	}

	private static bool IsClearBefore(string text, int start) => start > text.Length || char.IsWhiteSpace(text[start - 1]);

	private static bool StartsValueAt(string text, int start) => start < text.Length && !char.IsWhiteSpace(text[start]);

	private static bool Prefers(PositionTable positions, WordTable? words)
	{
		bool empty = false;
		bool spaced = false;
		foreach (SuggestionLine row in positions.Rows.SelectMany(static rows => rows))
		{
			for (int column = 0; column <= positions.Starts.Length; column++)
			{
				ReadOnlySpan<char> cell = CellAt(row.Text, positions.Starts, column).Trim();
				empty |= cell.IsEmpty;
				foreach (char character in cell)
				{
					spaced |= char.IsWhiteSpace(character);
				}
			}
		}

		if (!empty && !spaced)
		{
			return false;
		}

		if (words is null)
		{
			return true;
		}

		if (positions.RowCount < words.RowCount)
		{
			return false;
		}

		HashSet<SuggestionLine> taken = [.. words.Rows.SelectMany(static rows => rows)];
		return words.Header is null || empty || positions.Rows.SelectMany(static rows => rows).Any(row => !taken.Contains(row));
	}

	private static SuggestionPlan PlanWords(WordTable table, IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		// A copy of a header of phrases has another number of words than a row, so it cannot be a row that is dropped.
		bool[] unshown = table.Header is { } header && IsRow(header.Line, table.Width)
			? UnshownHeaders(samples, header.Line, line => IsRow(line, table.Width) && !IsSameWords(line, header.Line))
			: new bool[samples.Count];
		List<IReadOnlyList<List<string>[]>> expected = [];
		for (int sample = 0; sample < samples.Count; sample++)
		{
			int? from = table.Header is null ? null : table.FirstLines[sample];
			int missed = CountMissed(samples[sample], table.Rows[sample], from, line => IsRow(line, table.Width));
			// A sample with such a line, one that passes over rows or one that drops a line which may be data expects nothing: no records may then count as extracting it.
			expected.Add(missed > 0 || table.PassesOverRows[sample] || unshown[sample]
				? []
				: [.. table.Rows[sample].Select(static row => SuggestionPlan.Record(row.Tokens))]);
		}

		SuggestionPlan plan = new()
		{
			Comment = $"one record per table row; columns: {table.Width.ToString(CultureInfo.InvariantCulture)}.",
			ExpectedBySample = expected,
			Evidence = table.RowCount,
		};
		IReadOnlyList<string> labels = table.Header?.Labels ?? [.. Enumerable.Repeat(string.Empty, table.Width)];
		List<string> names = SuggestionNames.Create(labels);
		foreach (string name in names)
		{
			plan.Fields.Add(new SuggestionPlan.Field { Name = name, Pattern = SuggestionPlan.Field.WORD });
		}

		foreach (SuggestionLine row in table.Rows.SelectMany(static rows => rows))
		{
			for (int column = 0; column < table.Width; column++)
			{
				plan.Fields[column].Values.Add(row.Tokens[column]);
			}
		}

		string cells = string.Join(@"\s+", plan.Fields.Select(static field => "{{" + field.Name + "}}"));
		AddRules(plan, LinesAfter(samples, table.FirstLines), table.Header?.Line, @"\s*" + cells + @"\s*$");
		return plan;
	}

	private static SuggestionPlan PlanPositions(PositionTable table, IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		bool[] unshown = UnshownHeaders(samples, table.Header, line => IsPositionRow(line, table.Header, table.Starts));
		List<IReadOnlyList<List<string>[]>> expected = [];
		for (int sample = 0; sample < samples.Count; sample++)
		{
			HashSet<SuggestionLine> rows = [.. table.Rows[sample]];
			int missed = CountMissed(samples[sample], table.Rows[sample], table.FirstLines[sample], line => rows.Contains(line) || IsSameWords(line, table.Header));
			// A sample with such a line, one that passes over rows or one that drops a line which may be data expects nothing: no records may then count as extracting it.
			expected.Add(missed > 0 || unshown[sample] || PassesOverPositionRows(samples[sample], table, sample)
				? []
				: [.. table.Rows[sample].Select(row => SuggestionPlan.Record(Cells(row, table.Starts)))]);
		}

		int width = table.Starts.Length + 1;
		SuggestionPlan plan = new()
		{
			Comment = $"one record per row of a table with columns at fixed positions; columns: {width.ToString(CultureInfo.InvariantCulture)}.",
			ExpectedBySample = expected,
			Evidence = table.RowCount,
		};
		List<string> labels = [];
		for (int column = 0; column < width; column++)
		{
			labels.Add(string.Join(' ', CellAt(table.Header.Text, table.Starts, column).ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
		}

		List<string> names = SuggestionNames.Create(labels);
		for (int column = 0; column < width; column++)
		{
			// The last column runs to the end of the line; every other one ends at least one space before the next column starts.
			string pattern = column == table.Starts.Length
				? SuggestionPatterns.LAST_CELL
				: SuggestionPatterns.Cell(table.Starts[column] - (column == 0 ? 0 : table.Starts[column - 1]) - 1);
			plan.Fields.Add(new SuggestionPlan.Field { Name = names[column], Pattern = pattern });
		}

		foreach (SuggestionLine row in table.Rows.SelectMany(static rows => rows))
		{
			for (int column = 0; column < width; column++)
			{
				string value = CellAt(row.Text, table.Starts, column).Trim().ToString();
				if (value.Length > 0)
				{
					plan.Fields[column].Values.Add(value);
				}
			}
		}

		AddRules(plan, LinesAfter(samples, table.FirstLines), table.Header, SuggestionPatterns.PositionRow(names, table.Starts));
		return plan;
	}

	// Whether a line above the header of a table of positions has the shape of a row and looks like data, so that it would be lost without a word.
	private static bool PassesOverPositionRows(IReadOnlyList<SuggestionLine> lines, PositionTable table, int sample)
	{
		(HashSet<string> Values, bool Numeric)[] columns = Summarize([.. table.Rows.SelectMany(static rows => rows).Select(row => Cells(row, table.Starts))], table.Starts.Length + 1);
		return lines
			.Take(table.FirstLines[sample] - 1)
			.Any(line => IsPositionRow(line, table.Header, table.Starts) && LooksLikeData(Cells(line, table.Starts), columns));
	}

	private static string[] Cells(SuggestionLine line, int[] starts) =>
		[.. Enumerable.Range(0, starts.Length + 1).Select(column => CellAt(line.Text, starts, column).Trim().ToString())];

	// The values of each column of the rows, and whether every one of them has a digit: a line is then tested against sets and not against every row. The reading by position computes them once for each sample, and there are at most sixteen.
	private static (HashSet<string> Values, bool Numeric)[] Summarize(IReadOnlyList<IReadOnlyList<string>> rows, int width)
	{
		(HashSet<string> Values, bool Numeric)[] columns = new (HashSet<string> Values, bool Numeric)[width];
		for (int column = 0; column < width; column++)
		{
			HashSet<string> values = new(rows.Select(row => row[column]).Where(static value => value.Length > 0), StringComparer.Ordinal);
			columns[column] = (values, values.Count > 0 && values.All(static value => value.Any(char.IsAsciiDigit)));
		}

		return columns;
	}

	// Data is like the rows in at least half of its cells; prose is not, even prose with a number in it.
	private static bool LooksLikeData(IReadOnlyList<string> cells, (HashSet<string> Values, bool Numeric)[] columns)
	{
		int filled = 0;
		int alike = 0;
		for (int column = 0; column < columns.Length; column++)
		{
			string cell = cells[column];
			if (cell.Length == 0)
			{
				continue;
			}

			filled++;
			if (columns[column].Values.Contains(cell) || (columns[column].Numeric && cell.Any(char.IsAsciiDigit)))
			{
				alike++;
			}
		}

		return filled > 0 && (alike * 2) >= filled;
	}

	private static IEnumerable<SuggestionLine> LinesAfter(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples, int[] firstLines) =>
		samples.SelectMany((lines, sample) => lines.Skip(firstLines[sample]));

	// The lines that are lost between the header, or the first row of a table without one, and the last row.
	private static int CountMissed(IReadOnlyList<SuggestionLine> lines, List<SuggestionLine> rows, int? afterHeader, Func<SuggestionLine, bool> isTaken)
	{
		if (rows.Count == 0)
		{
			return 0;
		}

		int missed = 0;
		for (int index = afterHeader ?? (rows[0].Index + 1); index < rows[^1].Index; index++)
		{
			SuggestionLine line = lines[index];
			if (line.Kind is not (SuggestionLine.LineKind.Blank or SuggestionLine.LineKind.Separator) && !isTaken(line))
			{
				missed++;
			}
		}

		return missed;
	}

	private static void AddRules(SuggestionPlan plan, IEnumerable<SuggestionLine> linesAfterHeader, SuggestionLine? header, string rowPattern)
	{
		SuggestionPlan.State rows = plan.Start;
		if (header is not null)
		{
			string headerPattern = @"\s*" + SuggestionPatterns.Words(header.Tokens) + @"\s*$";
			plan.Start.Rules.Add(new SuggestionPlan.Rule(headerPattern, "goto Table"));
			rows = new SuggestionPlan.State("Table");
			plan.States.Add(rows);
			rows.Rules.Add(new SuggestionPlan.Rule(headerPattern, null));
		}

		char[] marks = [.. linesAfterHeader.Where(static line => line.Kind == SuggestionLine.LineKind.Separator).SelectMany(static line => line.Text).Where(static character => !char.IsWhiteSpace(character)).Distinct().Order()];
		if (marks.Length > 0)
		{
			rows.Rules.Add(new SuggestionPlan.Rule(SuggestionPatterns.MarkLine(marks), null));
		}

		rows.Rules.Add(new SuggestionPlan.Rule(rowPattern, "emit"));
	}

	private static Run? FindLongestRun(IReadOnlyList<SuggestionLine> lines)
	{
		Run? best = null;
		foreach (Run run in Runs(lines))
		{
			if (best is not { } current || IsBetter(run, current))
			{
				best = run;
			}
		}

		return best;
	}

	// The runs of adjacent lines with the same number of words, in order.
	private static IEnumerable<Run> Runs(IReadOnlyList<SuggestionLine> lines)
	{
		int index = 0;
		while (index < lines.Count)
		{
			if (!IsRow(lines[index], lines[index].Tokens.Count))
			{
				index++;
				continue;
			}

			int width = lines[index].Tokens.Count;
			int end = index + 1;
			while (end < lines.Count && IsRow(lines[end], width))
			{
				end++;
			}

			yield return new Run(index, end - index, width);
			index = end;
		}
	}

	private static bool IsBetter(Run run, Run current) => run.Count > current.Count || (run.Count == current.Count && run.Width > current.Width);

	// The header of the longest run and the sample that holds it: the run's own, or else the first one of another sample over a run of its width, because the sample with the most rows may be the one that was cut off below its header.
	private static (int Sample, Header? Header) FindHeaderOfWidth(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples, int home, Run run)
	{
		if (FindHeader(samples[home], run) is { } own)
		{
			return (home, own);
		}

		for (int sample = 0; sample < samples.Count; sample++)
		{
			if (sample == home)
			{
				continue;
			}

			foreach (Run other in Runs(samples[sample]).Where(candidate => candidate.Width == run.Width))
			{
				if (FindHeader(samples[sample], other) is { } found)
				{
					return (sample, found);
				}
			}
		}

		return (home, null);
	}

	private static Header? FindHeader(IReadOnlyList<SuggestionLine> lines, Run run)
	{
		SuggestionLine first = lines[run.Start];
		if (run.Count >= 2 && OpensWithHeader(first, [.. lines.Skip(run.Start + 1).Take(run.Count - 1)]))
		{
			return new Header(first, first.Tokens);
		}

		int above = run.Start - 1;
		if (above >= 0 && lines[above].Kind == SuggestionLine.LineKind.Separator)
		{
			above--;
		}

		if (above < 0 || !SuggestionLines.IsLabelLine(lines[above]))
		{
			return null;
		}

		SuggestionLine candidate = lines[above];
		if (candidate.Tokens.Count == run.Width)
		{
			return new Header(candidate, candidate.Tokens);
		}

		List<string> phrases = SuggestionLines.SplitOnWideGaps(candidate.Text);
		return phrases.Count == run.Width ? new Header(candidate, phrases) : null;
	}

	// Whether a sample has the header itself: a line of its words is the header of one of its runs of the width of the table.
	private static bool HoldsHeader(IReadOnlyList<SuggestionLine> lines, int width, SuggestionLine header) =>
		Runs(lines).Any(run => run.Width == width && FindHeader(lines, run) is { } found && IsSameWords(found.Line, header));

	// The samples that hold a line of the header's words which nothing there shows to be a header: it may be data, which the template drops. Each such line is asked for itself, because one that is shown says nothing about another. Where no line of any sample is shown, which only the reading by position allows, the columns are the only sign of the header.
	private static bool[] UnshownHeaders(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples, SuggestionLine header, Func<SuggestionLine, bool> isRow)
	{
		List<bool>[] shown = [.. samples.Select(lines => lines.Where(line => IsSameWords(line, header)).Select(line => IsShown(lines, line, isRow)).ToList())];
		bool any = shown.Any(static copies => copies.Contains(true));
		return [.. shown.Select(copies => any && copies.Contains(false))];
	}

	// A line shows itself to be a header when rows follow it, blank lines and separator lines aside, and either a separator is drawn right under it or the rows make it a header as they do at the start of a run. The rows end at the next line of the same words, which is asked about itself, so that every line is read once.
	private static bool IsShown(IReadOnlyList<SuggestionLine> lines, SuggestionLine line, Func<SuggestionLine, bool> isRow)
	{
		int next = line.Index + 1;
		bool underlined = next < lines.Count && lines[next].Kind == SuggestionLine.LineKind.Separator;
		List<SuggestionLine> below = [.. lines.Skip(next).SkipWhile(static other => other.Kind is SuggestionLine.LineKind.Blank or SuggestionLine.LineKind.Separator).TakeWhile(isRow)];
		return below.Count > 0 && (underlined || OpensWithHeader(line, below));
	}

	// The position after the first line that holds the words of the header; the end of the sample when it has none, so that it has no row.
	private static int AfterHeader(IReadOnlyList<SuggestionLine> lines, SuggestionLine header) =>
		lines.FirstOrDefault(line => IsSameWords(line, header)) is { } found ? found.Index + 1 : lines.Count;

	private static bool IsSameWords(SuggestionLine line, SuggestionLine other) => line.Tokens.SequenceEqual(other.Tokens, StringComparer.Ordinal);

	private static bool OpensWithHeader(SuggestionLine first, List<SuggestionLine> below) =>
		SuggestionLines.IsLabelLine(first) ? below.Exists(SuggestionLines.HasDigit) : SuggestionLines.IsNumberedHeader(first, below);

	private static bool IsRow(SuggestionLine line, int width) =>
		line.Kind == SuggestionLine.LineKind.Other && line.Tokens.Count == width && width is >= MIN_COLUMNS and <= MAX_COLUMNS;

	private readonly record struct Run(int Start, int Count, int Width);

	private sealed record Header(SuggestionLine Line, IReadOnlyList<string> Labels);

	private sealed record WordTable(int Width, Header? Header, int[] FirstLines, bool[] PassesOverRows, List<SuggestionLine>[] Rows)
	{
		internal int RowCount => Rows.Sum(static rows => rows.Count);
	}

	private sealed record PositionTable(SuggestionLine Header, int[] Starts, int[] FirstLines, List<SuggestionLine>[] Rows)
	{
		internal int RowCount => Rows.Sum(static rows => rows.Count);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

internal static partial class SuggestionTable
{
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
}

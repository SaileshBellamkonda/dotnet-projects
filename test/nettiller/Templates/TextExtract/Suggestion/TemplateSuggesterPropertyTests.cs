// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Seeded randomized tests of what <see cref="TemplateSuggestion.ExtractsSample"/> promises, over generated sets of samples of one table.
/// The generator knows which lines of each sample are data, so the answer is judged without any help of the suggester.
/// </summary>
/// <remarks>
/// <para>
/// The generated sets stay within what the shape of the text can tell. A line of words over a row with a digit, or over a separator,
/// reads as a header and is never data here; text after the last row is never data; and every set has a sample that shows the header.
/// Data lines that repeat the words of the header stand in samples without any digit.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the sets reproducible; nothing here is security related.")]
public sealed class TemplateSuggesterPropertyTests
{
	private const int SEED = 1709;
	private const int ITERATIONS = 600;

	private static readonly string[][] _headers = [["aa", "up", "server"], ["Port", "Status", "Role"]];
	private static readonly string[] _words = ["aa", "bb", "cc", "dd"];
	private static readonly string[] _states = ["up", "down"];
	private static readonly string[] _roles = ["server", "phone", "printer"];

	private enum SampleShape
	{
		Shown,
		BlankBelowHeader,
		HeaderOverWords,
		HeaderWordsAreData,
		HeaderWordsAreDataLater,
		HeaderWordsAreDataBelowTheHeader,
		NoHeader,
		ShortRow,
	}

	/// <summary>When a suggestion claims to extract the samples, every data line of every sample yields its record, and no record is anything but a data line or the header.</summary>
	/// <param name="fixedColumns">Whether the cells stand at fixed positions, some of them with two words.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Suggest_GeneratedSamplesThatAreClaimed_YieldEveryDataLine(bool fixedColumns)
	{
		// Arrange
		Random random = new(SEED);
		int claimed = 0;
		int refused = 0;

		for (int iteration = 0; iteration < ITERATIONS; iteration++)
		{
			string[] header = _headers[random.Next(_headers.Length)];
			List<Sample> samples = [Create(random, SampleShape.Shown, header, fixedColumns)];
			int others = random.Next(1, 4);
			for (int other = 0; other < others; other++)
			{
				samples.Insert(random.Next(samples.Count + 1), Create(random, (SampleShape)random.Next((int)SampleShape.ShortRow + 1), header, fixedColumns));
			}

			// Act
			TemplateSuggestion suggestion = TemplateSuggester.Suggest([.. samples.Select(static sample => sample.Text)]);

			// Assert
			if (!suggestion.ExtractsSample)
			{
				refused++;
				continue;
			}

			claimed++;
			Assert.NotNull(suggestion.Template);
			foreach (Sample sample in samples)
			{
				List<string> records =
				[
					.. suggestion.Template.Extract(sample.Text, cancellationToken: TestContext.Current.CancellationToken).Records
						.Select(static record => string.Join('|', Enumerable.Range(0, record.Count).Select(column => record[column].Text))),
				];
				string headerCells = string.Join('|', header);

				// Samples without a table are read one record per line, which holds every line and not only the data.
				bool byLine = suggestion.Template.Fields.Count == 1;
				List<string> data = byLine ? [.. sample.Data.Select(static line => Words(line.Replace('|', ' ')))] : [.. sample.Data];
				List<string> found = byLine ? [.. records.Select(Words)] : records;
				Assert.True(
					IsPartOf(data, found) && (byLine || found.TrueForAll(record => data.Contains(record) || record == headerCells)),
					Describe(iteration, samples, sample, records));
			}
		}

		// Both answers occur often, so the property is not held by never claiming.
		Assert.True(claimed >= 50, $"claimed {claimed.ToString(CultureInfo.InvariantCulture)}");
		Assert.True(refused >= 50, $"refused {refused.ToString(CultureInfo.InvariantCulture)}");
	}

	/// <summary>Samples that all show their header, over rows that each have a digit, are claimed.</summary>
	/// <param name="fixedColumns">Whether the cells stand at fixed positions, some of them with two words.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Suggest_GeneratedSamplesThatShowTheHeader_AreClaimed(bool fixedColumns)
	{
		// Arrange
		Random random = new(SEED);

		for (int iteration = 0; iteration < ITERATIONS; iteration++)
		{
			string[] header = _headers[random.Next(_headers.Length)];
			List<Sample> samples = [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => Create(random, SampleShape.Shown, header, fixedColumns))];

			// Act
			TemplateSuggestion suggestion = TemplateSuggester.Suggest([.. samples.Select(static sample => sample.Text)]);

			// Assert
			Assert.True(suggestion.ExtractsSample, Describe(iteration, samples, samples[0], []));
		}
	}

	private static Sample Create(Random random, SampleShape shape, string[] header, bool fixedColumns)
	{
		List<string> lines = [];
		List<string> data = [];

		void AddRow(string[] cells)
		{
			lines.Add(Format(cells, fixedColumns));
			data.Add(string.Join('|', cells));
		}

		string[] Row(bool digit) =>
		[
			digit ? "Gi" + random.Next(1, 100).ToString(CultureInfo.InvariantCulture) : _words[random.Next(_words.Length)],
			_states[random.Next(_states.Length)],
			_roles[random.Next(_roles.Length)],
		];

		int rows = random.Next(1, 5);
		switch (shape)
		{
			case SampleShape.Shown:
				if (random.Next(4) == 0)
				{
					// Prose of as many words as a row would count as a row where the cells are not read at positions.
					lines.Add(fixedColumns ? "Printed by the night shift" : "Seen at noon");
					lines.Add(string.Empty);
				}

				lines.Add(Format(header, fixedColumns));
				if (random.Next(4) == 0)
				{
					lines.Add("------------");
				}

				for (int row = 0; row < rows; row++)
				{
					string[] cells = Row(digit: true);

					// A cell of two words stands between two rows without one, so that it is never the first or the last row.
					if (fixedColumns && row == 0)
					{
						AddRow(cells);
						AddRow([Row(digit: true)[0], "administratively down", "phone"]);
					}

					AddRow(cells);
				}

				if (random.Next(4) == 0)
				{
					lines.Add("Total of 2 ports shown");
				}

				break;
			case SampleShape.BlankBelowHeader:
				lines.Add(Format(header, fixedColumns));
				lines.Add(string.Empty);
				for (int row = 0; row < rows; row++)
				{
					AddRow(Row(digit: true));
				}

				break;
			case SampleShape.HeaderOverWords:
				lines.Add(Format(header, fixedColumns));
				for (int row = 0; row < rows; row++)
				{
					AddRow(Row(digit: false));
				}

				break;
			case SampleShape.HeaderWordsAreData:
			case SampleShape.HeaderWordsAreDataLater:
				int at = shape == SampleShape.HeaderWordsAreData ? 0 : random.Next(1, rows + 1);
				for (int row = 0; row <= rows; row++)
				{
					AddRow(row == at ? header : Row(digit: false));
				}

				break;
			case SampleShape.HeaderWordsAreDataBelowTheHeader:
				lines.Add(Format(header, fixedColumns));
				for (int row = 0; row < rows; row++)
				{
					AddRow(Row(digit: true));
				}

				AddRow(header);
				for (int row = random.Next(3); row > 0; row--)
				{
					AddRow(Row(digit: false));
				}

				break;
			case SampleShape.NoHeader:
				// Rows of words only after the rows with a digit, so that none of them reads as a header.
				int withDigit = random.Next(rows + 1);
				for (int row = 0; row < rows; row++)
				{
					AddRow(Row(row < withDigit));
				}

				break;
			default:
				// A row without its last cell, never the last row.
				lines.Add(Format(header, fixedColumns));
				int cut = random.Next(rows);
				for (int row = 0; row <= rows; row++)
				{
					string[] cells = Row(digit: true);
					if (row == cut)
					{
						lines.Add(Format(cells[..2], fixedColumns));
						data.Add(string.Join('|', cells[0], cells[1], string.Empty));
					}
					else
					{
						AddRow(cells);
					}
				}

				break;
		}

		return new Sample(shape, string.Join('\n', lines) + "\n", data);
	}

	private static string Format(string[] cells, bool fixedColumns) =>
		fixedColumns ? string.Concat(cells.Select(static (cell, column) => cell.PadRight(column == 0 ? 10 : 23))).TrimEnd() : string.Join(' ', cells);

	private static string Words(string line) => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

	// Whether the records hold the data lines in their order.
	private static bool IsPartOf(List<string> data, List<string> records)
	{
		int next = 0;
		foreach (string record in records)
		{
			if (next < data.Count && record == data[next])
			{
				next++;
			}
		}

		return next == data.Count;
	}

	private static string Describe(int iteration, IReadOnlyList<Sample> samples, Sample failing, IReadOnlyList<string> records) =>
		$"seed {SEED.ToString(CultureInfo.InvariantCulture)}, iteration {iteration.ToString(CultureInfo.InvariantCulture)}, failing {failing.Shape}; records [{string.Join(", ", records)}]; data [{string.Join(", ", failing.Data)}]\n"
		+ string.Join("\n=== next sample ===\n", samples.Select(static sample => $"({sample.Shape})\n{sample.Text}"));

	private sealed record Sample(SampleShape Shape, string Text, IReadOnlyList<string> Data);
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Plans a template for the key and value lines of one or more samples: a field for each key.
/// </summary>
/// <remarks>
/// <para>
/// A key and value line has a key, a colon or an equals sign and a value (see <see cref="SuggestionLines"/>); at least two such lines with a value, in all samples together, make the shape. Each distinct key is a field, in the order of
/// its first line, and a rule reads its line. A record never spans two samples. The first key of a sample opens blocks when the sample has it more than once, or, when no sample shows that, when two or more samples have a key and all
/// of them start with the same one. Such a key starts a new record at each of its lines, so that a sample of blocks yields a record for each block; otherwise each sample is one record. Where two samples repeat different first keys,
/// the earlier sample wins. A key that occurs twice in one record collects its values in a list. Keys beyond the first two hundred and fifty-six get no field.
/// </para>
/// </remarks>
internal static class SuggestionKeyValue
{
	private const int MIN_VALUED_LINES = 2;
	private const int MAX_FIELDS = 256;

	/// <summary>Plans a template for the key and value lines of the samples.</summary>
	/// <param name="samples">The lines of each sample, in the order of the samples.</param>
	/// <returns>The plan, with the number of records that it expects of each sample, or <see langword="null"/> when the samples hold too few key and value lines.</returns>
	internal static SuggestionPlan? TryPlan(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		ArgumentNullException.ThrowIfNull(samples);

		List<List<SuggestionLine>> keyLines = [];
		foreach (IReadOnlyList<SuggestionLine> lines in samples)
		{
			keyLines.Add([.. lines.Where(static line => line.Kind == SuggestionLine.LineKind.KeyValue)]);
		}

		int valued = keyLines.Sum(static lines => lines.Count(static line => line.Value.Length > 0));
		if (valued < MIN_VALUED_LINES)
		{
			return null;
		}

		string? blockKey = FindBlockKey(keyLines);

		List<string> keys = [];
		Dictionary<string, char> separators = new(StringComparer.Ordinal);
		Dictionary<string, List<string>> values = new(StringComparer.Ordinal);
		HashSet<string> collected = new(StringComparer.Ordinal);
		Dictionary<string, int> seenInBlock = new(StringComparer.Ordinal);
		foreach (List<SuggestionLine> sampleLines in keyLines)
		{
			// Each sample is extracted on its own, so no block goes on from the sample before it.
			seenInBlock.Clear();
			foreach (SuggestionLine line in sampleLines)
			{
				if (string.Equals(line.Key, blockKey, StringComparison.Ordinal))
				{
					seenInBlock.Clear();
				}

				seenInBlock[line.Key] = seenInBlock.GetValueOrDefault(line.Key) + 1;
				if (seenInBlock[line.Key] == 2)
				{
					collected.Add(line.Key);
				}

				if (!separators.ContainsKey(line.Key) && keys.Count < MAX_FIELDS)
				{
					keys.Add(line.Key);
					separators[line.Key] = line.Separator;
					values[line.Key] = [];
				}

				if (line.Value.Length > 0 && values.TryGetValue(line.Key, out List<string>? known))
				{
					known.Add(line.Value);
				}
			}
		}

		List<IReadOnlyList<List<string>[]>> expected = [.. keyLines.Select(lines => ExpectedRecords(lines, blockKey, keys))];
		SuggestionPlan plan = new()
		{
			Comment = $"one record per block of key and value lines; keys: {keys.Count.ToString(CultureInfo.InvariantCulture)}.",
			ExpectedBySample = expected,
			Evidence = valued,
		};
		List<string> names = SuggestionNames.Create(keys);
		for (int index = 0; index < keys.Count; index++)
		{
			string key = keys[index];
			SuggestionPlan.Field field = new() { Name = names[index], Pattern = SuggestionPlan.Field.REST_OF_LINE, IsCollect = collected.Contains(key) };
			field.Values.AddRange(values[key]);
			plan.Fields.Add(field);

			string lead = @"\s*" + SuggestionPatterns.Words(key.Split(' ')) + @"\s*" + SuggestionPatterns.Escape(separators[key].ToString());
			if (string.Equals(key, blockKey, StringComparison.Ordinal))
			{
				plan.Start.Rules.Add(new SuggestionPlan.Rule(lead, "emit, fall-through"));
			}

			plan.Start.Rules.Add(new SuggestionPlan.Rule(lead + @"(?:\s+{{" + names[index] + @"}})?\s*$", null));
		}

		return plan;
	}

	// The records of a sample are its blocks when a key opens blocks, and otherwise one when it has a key with a value. Each holds the values of the sample's lines, so that a line that no rule takes, such as one with another sign than the first line of its key, does not pass unnoticed.
	private static List<List<string>[]> ExpectedRecords(List<SuggestionLine> lines, string? blockKey, List<string> keys)
	{
		List<List<string>[]> records = [];
		if (blockKey is null && lines.Exists(static line => line.Value.Length > 0))
		{
			records.Add(EmptyRecord(keys.Count));
		}

		foreach (SuggestionLine line in lines)
		{
			if (string.Equals(line.Key, blockKey, StringComparison.Ordinal))
			{
				records.Add(EmptyRecord(keys.Count));
			}

			// A key beyond the limit has no field. Values before the first block make a record of their own, which the number of records shows.
			int field = keys.IndexOf(line.Key);
			if (field >= 0 && line.Value.Length > 0 && records.Count > 0)
			{
				records[^1][field].Add(line.Value);
			}
		}

		return records;
	}

	private static List<string>[] EmptyRecord(int fields) => [.. Enumerable.Range(0, fields).Select(static _ => new List<string>())];

	// The key whose every line starts a new record, or null when each sample is one record: the first key of the first sample that repeats its first key, or else the first key that all of two or more samples with a key start with.
	private static string? FindBlockKey(List<List<SuggestionLine>> keyLines)
	{
		List<string> openers = [];
		foreach (List<SuggestionLine> lines in keyLines.Where(static found => found.Count > 0))
		{
			string opener = lines[0].Key;
			if (lines.Skip(1).Any(line => string.Equals(line.Key, opener, StringComparison.Ordinal)))
			{
				return opener;
			}

			openers.Add(opener);
		}

		return openers.Count >= 2 && openers.TrueForAll(key => string.Equals(key, openers[0], StringComparison.Ordinal)) ? openers[0] : null;
	}
}

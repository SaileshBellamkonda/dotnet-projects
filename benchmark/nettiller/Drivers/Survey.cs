// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;


namespace GoldBull.NetTiller.Drivers;

/// <summary>Measures every built-in expression by itself, and compares what the engines match.</summary>
/// <remarks>BenchmarkDotNet would need hours for every expression, engine and input, so these are plain stopwatch measurements: the best of the repeats, after a warm-up pass.</remarks>
internal static class Survey
{
	private static readonly string[] _lineOwners = ["BuiltInRedactionRules.", "BuiltInConfigPatterns.", "FamilyVolatileLineRule.", "RedactionRule."];

	/// <summary>Tells whether a use site matches an expression against one line at a time.</summary>
	/// <param name="entry">The expression.</param>
	/// <returns><see langword="true"/> for a redaction or volatile-line rule.</returns>
	public static bool IsLineRule(PatternEntry entry) => Array.Exists(_lineOwners, owner => entry.Name.StartsWith(owner, StringComparison.Ordinal));

	/// <summary>Writes, for every expression, the construction cost, the match cost on each input and the allocation, as tab-separated text.</summary>
	/// <param name="path">The file to write.</param>
	public static void Match(string path)
	{
		(string Name, string Text)[] inputs =
		[
			("reply600", SyntheticText.Reply(SyntheticText.MEDIAN)),
			("reply2k", SyntheticText.Reply(SyntheticText.LARGE)),
			("reply93k", SyntheticText.Reply(SyntheticText.LARGEST)),
			("config4m", SyntheticText.Configuration(SyntheticText.CONFIGURATION)),
		];
		string[] lines = [.. inputs[3].Text.Split('\n')];
		using StreamWriter output = new(path);
		output.WriteLine("index\tname\tengine\truntimeType\tnonBacktracking\tconstructUs\tconstructBytes\t" + string.Join('\t', inputs.Select(static input => $"{input.Name}Us\t{input.Name}Bytes")));
		for (int index = 0; index < BuiltInPatterns.All.Count; index++)
		{
			PatternEntry entry = BuiltInPatterns.All[index];
			foreach (Engine engine in Enum.GetValues<Engine>())
			{
				_ = Engines.Create(engine, entry.Pattern, entry.Options);
				(double construct, long constructBytes) = Measure(() => Engines.Create(engine, entry.Pattern, entry.Options));
				Regex regex = Engines.Create(engine, entry.Pattern, entry.Options);
				output.Write(string.Create(CultureInfo.InvariantCulture, $"{index}\t{entry.Name}\t{engine}\t{regex.GetType().Name}\t{(regex.Options & RegexOptions.NonBacktracking) != 0}\t{construct:F2}\t{constructBytes}"));
				foreach ((string name, string text) in inputs)
				{
					Func<object> run = name == "config4m" && IsLineRule(entry) ? () => CountLines(regex, lines) : () => regex.Count(text);
					try
					{
						_ = run();
						(double time, long bytes) = Measure(run);
						output.Write(string.Create(CultureInfo.InvariantCulture, $"\t{time:F2}\t{bytes}"));
					}
					catch (RegexMatchTimeoutException)
					{
						output.Write("\ttimeout\t0");
					}
				}

				output.WriteLine();
			}
		}
	}

	/// <summary>
	/// Compares every match and every captured group of the linear-time engine with those of the generated code on short inputs strung together from the literal parts of each pattern, and writes the
	/// expressions that differ with the shortest input that shows it.
	/// </summary>
	public static void Same()
	{
		string[] lines = new string[BuiltInPatterns.All.Count];
		int compared = 0;
		Parallel.For(0, lines.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, index =>
		{
			PatternEntry entry = BuiltInPatterns.All[index];
			Regex linear = Engines.Create(Engine.NonBacktracking, entry.Pattern, entry.Options);
			if ((linear.Options & RegexOptions.NonBacktracking) == 0)
			{
				return;
			}

			Regex generated = Engines.Create(Engine.Generated, entry.Pattern, entry.Options);
			_ = Interlocked.Increment(ref compared);
			string? shortest = null;
			bool boundaries = false;
			foreach (string input in Fuzz(entry, index))
			{
				string? first = Describe(generated, input, groups: true);
				string? second = Describe(linear, input, groups: true);
				if (first is null || second is null || string.Equals(first, second, StringComparison.Ordinal))
				{
					continue;
				}

				bool whole = !string.Equals(Describe(generated, input, groups: false), Describe(linear, input, groups: false), StringComparison.Ordinal);
				if (shortest is null || (whole && !boundaries) || (whole == boundaries && input.Length < shortest.Length))
				{
					shortest = input;
					boundaries |= whole;
				}
			}

			if (shortest is not null)
			{
				lines[index] = $"{entry.Name}\t{(boundaries ? "matches" : "groups")}\t{Show(entry.Pattern)}\t{Show(shortest)}\tgenerated {Describe(generated, shortest, groups: true)}\tlinear {Describe(linear, shortest, groups: true)}";
			}
		});

		foreach (string line in lines.OfType<string>())
		{
			Console.WriteLine(line);
		}

		Console.WriteLine($"compared {compared} expressions, {lines.OfType<string>().Count()} differ");
	}

	// Short strings of the literal parts of a pattern, cut parts of them, and separators, chosen by a fixed seed so that a run repeats.
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Test inputs, which have to repeat from run to run.")]
	private static IEnumerable<string> Fuzz(PatternEntry entry, int seed)
	{
		List<string> tokens = [.. HostileSearch.Tokens(entry.Pattern)];
		string[] parts = [.. tokens, .. tokens.Where(static token => token.Length > 1).Select(static token => token[..((token.Length + 1) / 2)]), " ", " ", "\n", "a", "1", "x", "\r\n"];
		Random random = new(seed);
		StringBuilder input = new();
		foreach (string sample in HostileSearch.Samples(entry))
		{
			yield return sample;
		}

		for (int round = 0; round < 4_000; round++)
		{
			input.Clear();
			for (int count = random.Next(1, 10); count > 0; count--)
			{
				input.Append(parts[random.Next(parts.Length)]);
				if (random.Next(3) == 0)
				{
					input.Append(' ');
				}
			}

			yield return input.ToString();
		}
	}

	/// <summary>Writes a text on one line, shortened.</summary>
	/// <param name="text">The text.</param>
	/// <returns>At most 120 characters of it with control characters escaped.</returns>
	public static string Show(string text) => Regex.Escape(text.Length > 120 ? text[..120] : text);

	private static string? Describe(Regex regex, string input, bool groups)
	{
		try
		{
			StringBuilder found = new();
			foreach (Match match in regex.Matches(input))
			{
				foreach (Group group in match.Groups.Cast<Group>().Take(groups ? int.MaxValue : 1))
				{
					found.Append(CultureInfo.InvariantCulture, $"[{group.Success},{group.Index},{group.Length}]");
				}

				found.Append(';');
			}

			return found.ToString();
		}
		catch (RegexMatchTimeoutException)
		{
			return null;
		}
	}

	private static int CountLines(Regex regex, string[] lines)
	{
		int count = 0;
		foreach (string line in lines)
		{
			count += regex.IsMatch(line) ? 1 : 0;
		}

		return count;
	}

	private static (double Microseconds, long Bytes) Measure(Func<object> run)
	{
		long before = GC.GetAllocatedBytesForCurrentThread();
		_ = run();
		long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
		double best = double.MaxValue;
		long start = Stopwatch.GetTimestamp();
		for (int repeat = 0; repeat < 3 || (repeat < 1_000 && Stopwatch.GetElapsedTime(start).TotalMilliseconds < 5); repeat++)
		{
			long begin = Stopwatch.GetTimestamp();
			_ = run();
			best = Math.Min(best, Stopwatch.GetElapsedTime(begin).TotalMicroseconds);
		}

		return (best, bytes);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Looks for the input that each expression takes longest on: inputs that repeat the literal parts of the pattern, then break off.
/// </summary>
/// <remarks>
/// A search, not a proof: an expression that no candidate slows down can still have a slow input. Candidates are screened at 1 Ki characters, and the slowest three are grown to 4 Ki (the longest
/// line the redactor scans), 64 Ki (the hard cap of the read window) and 1 Mi. Every run has the 5 second limit, so a result of "timeout" is a run that the limit stopped.
/// </remarks>
internal static partial class HostileSearch
{
	private const int SCREEN_LENGTH = 1_024;

	private const int KEPT = 3;

	private static readonly int[] _lengths = [4_096, 65_536, 1_048_576];

	private static readonly string[] _fillers = [" ", "\t", "\n", " \n", "a", "1", "a ", "1 ", "-", "a-", "a.", "\"", "\\", ": ", "[", "(", "x\n", "\r"];

	private static readonly string[] _suffixes = ["", "\u0001", "\n~"];

	/// <summary>Searches the expressions of a range and writes one line for each.</summary>
	/// <param name="engine">The way to build them.</param>
	/// <param name="path">The file to write.</param>
	public static void Run(Engine engine, string path)
	{
		string[] lines = new string[BuiltInPatterns.All.Count];
		Parallel.For(0, lines.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, index => lines[index] = Search(engine, index));
		File.WriteAllLines(path, lines.Prepend("index\tname\tms4k\tms64k\tms1m\tprefix\tpump\tsuffix"));
	}

	/// <summary>Gets the inputs of a file that <see cref="Run"/> wrote, for one expression, at the screen length.</summary>
	/// <param name="path">The file.</param>
	/// <param name="index">The expression.</param>
	/// <returns>The inputs.</returns>
	public static IEnumerable<string> Read(string path, int index)
	{
		foreach (string[] fields in File.ReadLines(path).Skip(1).Select(static line => line.Split('\t')))
		{
			if (int.Parse(fields[0], CultureInfo.InvariantCulture) == index)
			{
				yield return Build(Regex.Unescape(fields[5]), Regex.Unescape(fields[6]), Regex.Unescape(fields[7]), SCREEN_LENGTH);
			}
		}
	}

	/// <summary>Gets short inputs built from the literal parts of a pattern, many of which match it.</summary>
	/// <param name="entry">The expression.</param>
	/// <returns>The inputs.</returns>
	public static IEnumerable<string> Samples(PatternEntry entry)
	{
		List<string> tokens = Tokens(entry.Pattern);
		for (int first = 0; first < tokens.Count; first++)
		{
			yield return string.Join(' ', tokens.Skip(first).Take(5));
			yield return string.Concat(tokens.Skip(first).Take(5));
			yield return string.Join(' ', tokens.Take(first + 1)) + " example-value;";
			yield return "  " + string.Join(' ', tokens.Take(first + 1)) + " 7 \"example value\" {";
		}
	}

	private static string Search(Engine engine, int index)
	{
		PatternEntry entry = BuiltInPatterns.All[index];
		Regex regex = Engines.Create(engine, entry.Pattern, entry.Options);
		bool lineRule = Survey.IsLineRule(entry);
		PriorityQueue<(string Prefix, string Pump, string Suffix), double> slowest = new();
		List<string> tokens = [.. Tokens(entry.Pattern).Take(14)];
		List<string> prefixes = [string.Empty, .. Enumerable.Range(1, Math.Min(tokens.Count, 5)).Select(count => string.Join(' ', tokens.Take(count)) + " ")];
		List<string> pumps = [.. _fillers, .. tokens, .. tokens.Select(static token => token + " "), .. tokens.SelectMany(_ => tokens, static (first, second) => first + " " + second + " ")];
		int timeouts = 0;
		foreach (string pump in pumps.Distinct(StringComparer.Ordinal))
		{
			foreach (string prefix in prefixes)
			{
				foreach (string suffix in _suffixes)
				{
					if (timeouts >= KEPT)
					{
						break;
					}

					double time = Time(regex, Build(prefix, pump, suffix, SCREEN_LENGTH), lineRule);
					timeouts += double.IsPositiveInfinity(time) ? 1 : 0;
					slowest.Enqueue((prefix, pump, suffix), time);
					if (slowest.Count > KEPT)
					{
						_ = slowest.Dequeue();
					}
				}
			}
		}

		double[] worst = new double[_lengths.Length];
		(string Prefix, string Pump, string Suffix) input = default;
		while (slowest.TryDequeue(out (string Prefix, string Pump, string Suffix) candidate, out _))
		{
			for (int size = 0; size < _lengths.Length; size++)
			{
				// Once a length has run into the limit, a longer one does too.
				double time = double.IsPositiveInfinity(worst[size]) ? 0 : Best(regex, Build(candidate.Prefix, candidate.Pump, candidate.Suffix, _lengths[size]), lineRule);
				if (size > 0 && double.IsPositiveInfinity(worst[size - 1]))
				{
					time = double.PositiveInfinity;
				}

				if (time > worst[size])
				{
					worst[size] = time;
					input = candidate;
				}
			}
		}

		return string.Join('\t', [index.ToString(CultureInfo.InvariantCulture), entry.Name, .. worst.Select(Format), Escape(input.Prefix), Escape(input.Pump), Escape(input.Suffix)]);
	}

	private static string Format(double milliseconds) => double.IsPositiveInfinity(milliseconds) ? "timeout" : milliseconds.ToString("F3", CultureInfo.InvariantCulture);

	private static string Escape(string? text) => Regex.Escape(text ?? string.Empty);

	// The best of three runs where a run is short, so that the first compilation of the code and a neighbour on the processor do not count.
	private static double Best(Regex regex, string input, bool lineRule)
	{
		double best = Time(regex, input, lineRule);
		for (int repeat = 0; repeat < 2 && best < 500; repeat++)
		{
			best = Math.Min(best, Time(regex, input, lineRule));
		}

		return best;
	}

	// The milliseconds of finding every match; a line rule sees the lines one at a time. Infinity when the limit stops it.
	private static double Time(Regex regex, string input, bool lineRule)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			if (lineRule)
			{
				foreach (ReadOnlySpan<char> line in input.AsSpan().EnumerateLines())
				{
					_ = regex.Count(line);
				}
			}
			else
			{
				_ = regex.Count(input);
			}

			return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
		}
		catch (RegexMatchTimeoutException)
		{
			return double.PositiveInfinity;
		}
	}

	private static string Build(string prefix, string pump, string suffix, int length)
	{
		StringBuilder input = new(prefix, length + pump.Length + suffix.Length);
		while (input.Length < length - suffix.Length)
		{
			input.Append(pump);
		}

		return input.Append(suffix).ToString();
	}

	// The literal words and punctuation of a pattern, and one member of each class escape, in order.
	internal static List<string> Tokens(string pattern)
	{
		string text = Syntax().Replace(pattern, static match => match.Value switch
		{
			@"\s" => " \u0002 ",
			@"\d" => "1",
			@"\w" or @"\S" => "a",
			_ when match.Value.Length == 2 && match.Value[0] == '\\' && !char.IsLetterOrDigit(match.Value[1]) => match.Value[1..],
			_ => " ",
		});
		List<string> tokens = [];
		foreach (Match token in Literal().Matches(text))
		{
			if (!tokens.Contains(token.Value, StringComparer.Ordinal))
			{
				tokens.Add(token.Value);
			}
		}

		return tokens;
	}

	// Group openers, quantifiers, anchors, alternation and escapes: what is not literal text.
	[GeneratedRegex(@"\(\?(?:<[=!]|<[A-Za-z]+>|[:=!>]|[imsx-]+:?)|\(\?|\{\d+(?:,\d*)?\}|\\.|\[\^|[()|*+?^$.\[\]]", RegexOptions.CultureInvariant, 5000)]
	private static partial Regex Syntax();

	[GeneratedRegex(@"[A-Za-z0-9_-]+|[^A-Za-z0-9_\s\u0002-]", RegexOptions.CultureInvariant, 5000)]
	private static partial Regex Literal();
}

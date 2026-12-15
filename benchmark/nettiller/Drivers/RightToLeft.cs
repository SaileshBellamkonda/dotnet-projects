// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Drivers;

/// <summary>Tries one remedy for the generated code: reading an expression that ends at the end of the text from right to left.</summary>
internal static class RightToLeft
{
	/// <summary>Writes, for each expression that ran into the limit at 1 Mi characters and ends in <c>\z</c>, its time from right to left on the same input, and whether the last match ends where it did.</summary>
	/// <param name="hostile">The file of the generated engine that <see cref="HostileSearch.Run"/> wrote.</param>
	public static void Run(string hostile)
	{
		foreach (string[] fields in File.ReadLines(hostile).Skip(1).Select(static line => line.Split('\t')))
		{
			int index = int.Parse(fields[0], CultureInfo.InvariantCulture);
			PatternEntry entry = BuiltInPatterns.All[index];
			if (fields[4] != "timeout" || !entry.Pattern.EndsWith(@"\z", StringComparison.Ordinal))
			{
				continue;
			}

			Regex forward = Engines.Create(Engine.Generated, entry.Pattern, entry.Options);
			Regex backward = new(entry.Pattern, entry.Options | RegexOptions.RightToLeft, Engines.Limit);
			string input = HostileSearch.Read(hostile, index).First();
			string pump = Regex.Unescape(fields[6]);
			StringBuilder longInput = new(Regex.Unescape(fields[5]), 1_100_000);
			while (longInput.Length < 1_048_576)
			{
				longInput.Append(pump);
			}

			string text = longInput.Append(Regex.Unescape(fields[7])).ToString();
			long start = Stopwatch.GetTimestamp();
			string time;
			try
			{
				_ = backward.Match(text);
				time = Stopwatch.GetElapsedTime(start).TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture);
			}
			catch (RegexMatchTimeoutException)
			{
				time = "timeout";
			}

			int compared = 0;
			int differing = 0;
			foreach (string sample in HostileSearch.Samples(entry).Append(input).Append("lab-switch-01# ").Append("user@lab> ").Append("Password: ").Append("[edit]\nuser@lab# "))
			{
				compared++;
				Match first = forward.Matches(sample).LastOrDefault() ?? Match.Empty;
				Match second = backward.Match(sample);
				differing += first.Success != second.Success || (first.Success && first.Index + first.Length != second.Index + second.Length) ? 1 : 0;
			}

			Console.WriteLine($"{index}\t{entry.Name}\t{time}\t{differing} of {compared} differ");
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The small statistics of the throughput test: the median of a list, its range, and the load average of the host.
/// </summary>
internal static class PerfStatistics
{
	private const string NOT_AVAILABLE = "n/a";
	private const string LOAD_AVERAGE_FILE = "/proc/loadavg";
	private const int LOAD_AVERAGE_FIELDS = 3;

	private static readonly char[] _whitespace = [' ', '\t', '\r', '\n'];

	/// <summary>Gets the median of a list of values.</summary>
	/// <param name="values">The values, in any order; at least one.</param>
	/// <returns>The middle value, or the mean of the two middle values for an even count.</returns>
	/// <exception cref="ArgumentException"><paramref name="values"/> is empty.</exception>
	internal static double Median(IReadOnlyList<double> values)
	{
		ArgumentNullException.ThrowIfNull(values);
		if (values.Count == 0)
		{
			throw new ArgumentException("The median of no value is not defined.", nameof(values));
		}

		double[] sorted = [.. values];
		Array.Sort(sorted);
		int middle = sorted.Length / 2;
		return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
	}

	/// <summary>Gets the median, the smallest and the largest of a list of values.</summary>
	/// <param name="values">The values; at least one.</param>
	/// <returns>The range.</returns>
	/// <exception cref="ArgumentException"><paramref name="values"/> is empty.</exception>
	internal static PerfRange RangeOf(IReadOnlyList<double> values)
	{
		double median = Median(values);
		return new PerfRange(median, values.Min(), values.Max());
	}

	/// <summary>Reads the first three fields of the content of the load average file of the kernel.</summary>
	/// <param name="text">The content of the file, or <see langword="null"/>.</param>
	/// <returns>The averages of 1, 5 and 15 minutes separated by one blank, or <c>n/a</c> when the text does not start with three numbers.</returns>
	internal static string ParseLoadAverage(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return NOT_AVAILABLE;
		}

		string[] fields = text.Split(_whitespace, StringSplitOptions.RemoveEmptyEntries);
		if (fields.Length < LOAD_AVERAGE_FIELDS)
		{
			return NOT_AVAILABLE;
		}

		for (int index = 0; index < LOAD_AVERAGE_FIELDS; index++)
		{
			if (!double.TryParse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
			{
				return NOT_AVAILABLE;
			}
		}

		return string.Join(' ', fields.Take(LOAD_AVERAGE_FIELDS));
	}

	/// <summary>Reads the load average of the host.</summary>
	/// <returns>The averages of 1, 5 and 15 minutes, or <c>n/a</c> when the host has no such file.</returns>
	internal static string ReadLoadAverage()
	{
		return ReadLoadAverage(LOAD_AVERAGE_FILE);
	}

	/// <summary>Reads the load average from a file that has the format of the load average file of the kernel.</summary>
	/// <param name="path">The path of the file.</param>
	/// <returns>The averages of 1, 5 and 15 minutes, or <c>n/a</c> when the file does not exist, cannot be read or does not start with three numbers.</returns>
	internal static string ReadLoadAverage(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		try
		{
			return ParseLoadAverage(File.ReadAllText(path));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return NOT_AVAILABLE;
		}
	}
}

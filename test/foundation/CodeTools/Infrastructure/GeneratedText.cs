// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools;

/// <summary>
/// Reads facts out of the text the generator wrote, so tests can assert on a shape without matching whole files.
/// </summary>
internal static class GeneratedText
{
	private const string LOG_CALL_SUFFIX = ".Log(";
	private const string EVENT_ID_PREFIX = "new global::Microsoft.Extensions.Logging.EventId(";

	/// <summary>
	/// Gets the lines of a generated file, trimmed.
	/// </summary>
	/// <param name="text">The generated text.</param>
	/// <returns>The trimmed lines.</returns>
	public static IReadOnlyList<string> Lines(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return [.. text.Split('\n').Select(line => line.Trim())];
	}

	/// <summary>
	/// Gets the expression the generated <c>Log</c> call passes as the exception, which is <c>null</c> when the method has none.
	/// </summary>
	/// <param name="text">The generated text of a type with one logging method.</param>
	/// <returns>The argument.</returns>
	public static string ExceptionArgument(string text)
	{
		IReadOnlyList<string> lines = Lines(text);
		int call = IndexOfLogCall(lines);

		return lines[call + 4].TrimEnd(',');
	}

	/// <summary>
	/// Gets the level expression the generated <c>Log</c> call passes.
	/// </summary>
	/// <param name="text">The generated text of a type with one logging method.</param>
	/// <returns>The argument.</returns>
	public static string LevelArgument(string text)
	{
		IReadOnlyList<string> lines = Lines(text);
		int call = IndexOfLogCall(lines);

		return lines[call + 1].TrimEnd(',');
	}

	/// <summary>
	/// Gets the event id the generated <c>Log</c> call passes.
	/// </summary>
	/// <param name="text">The generated text of a type with one logging method.</param>
	/// <returns>The numeric id.</returns>
	public static int EventId(string text)
	{
		string line = Lines(text).First(candidate => candidate.StartsWith(EVENT_ID_PREFIX, StringComparison.Ordinal));
		int comma = line.IndexOf(',', StringComparison.Ordinal);

		return int.Parse(line.AsSpan(EVENT_ID_PREFIX.Length, comma - EVENT_ID_PREFIX.Length), CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Gets the event name expression the generated <c>Log</c> call passes.
	/// </summary>
	/// <param name="text">The generated text of a type with one logging method.</param>
	/// <returns>The name argument, for example <c>nameof(Hello)</c> or a quoted literal.</returns>
	public static string EventName(string text)
	{
		string line = Lines(text).First(candidate => candidate.StartsWith(EVENT_ID_PREFIX, StringComparison.Ordinal));
		int comma = line.IndexOf(',', StringComparison.Ordinal);
		int close = line.LastIndexOf(')');

		return line.Substring(comma + 1, close - comma - 1).Trim();
	}

	/// <summary>
	/// Counts the non-overlapping occurrences of a text.
	/// </summary>
	/// <param name="text">The text to search.</param>
	/// <param name="value">What to count.</param>
	/// <returns>The number of occurrences.</returns>
	public static int Count(string text, string value)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentException.ThrowIfNullOrEmpty(value);

		int count = 0;

		for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}

	private static int IndexOfLogCall(IReadOnlyList<string> lines)
	{
		for (int i = 0; i < lines.Count; i++)
		{
			if (lines[i].EndsWith(LOG_CALL_SUFFIX, StringComparison.Ordinal))
			{
				return i;
			}
		}

		throw new InvalidOperationException("The generated text has no Log call.");
	}
}

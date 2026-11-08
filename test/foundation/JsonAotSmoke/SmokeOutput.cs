// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// The output of the smoke host: deterministic lines on standard output that CI compares with <c>expected-output.txt</c>, and the count of checks that failed.
/// </summary>
/// <remarks>
/// A line never carries a path, a time or a generated identifier, because the same text must come out of every run and every build mode. Lines end in a line feed on every platform.
/// </remarks>
internal static class SmokeOutput
{
	private static int _failures;

	/// <summary>Gets the number of checks that failed.</summary>
	internal static int Failures => Volatile.Read(ref _failures);

	/// <summary>Starts the output of a step.</summary>
	/// <param name="step">The name of the step.</param>
	internal static void Section(string step) => Line("== " + step);

	/// <summary>Writes a value as JSON text and counts a failure when it is not the one that was expected.</summary>
	/// <param name="name">What the value is.</param>
	/// <param name="actual">The value the run found.</param>
	/// <param name="expected">The JSON text the value must have.</param>
	internal static void Fact(string name, JsonNode? actual, string expected)
	{
		string text = actual?.ToJsonString() ?? "null";
		Line(name + ": " + text);
		if (!string.Equals(text, expected, StringComparison.Ordinal))
		{
			Fail(name + " should be " + expected);
		}
	}

	/// <summary>Writes the result of a check, <c>ok</c> or <c>FAIL</c>, and counts a failure.</summary>
	/// <param name="what">What was checked.</param>
	/// <param name="condition">Whether the check held.</param>
	internal static void Check(string what, bool condition)
	{
		if (!condition)
		{
			_ = Interlocked.Increment(ref _failures);
		}

		Line((condition ? "ok " : "FAIL ") + what);
	}

	/// <summary>Writes the count of failed checks, the last line of the output.</summary>
	internal static void Result()
	{
		Section("result");
		Line("failed checks: " + Failures.ToString(CultureInfo.InvariantCulture));
	}

	private static void Fail(string what)
	{
		_ = Interlocked.Increment(ref _failures);
		Line("FAIL " + what);
	}

	private static void Line(string text)
	{
		Console.Out.Write(text);
		Console.Out.Write('\n');
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Prints the recorded runs of the two modes side by side.
/// </summary>
internal static class CompareVerb
{
	/// <summary>
	/// The help text.
	/// </summary>
	public const string USAGE = """
		Usage:
		compare --input <runs.jsonl>
		""";

	private const int SUCCEEDED = 0;

	private const int BAD_ARGUMENTS = 1;

	/// <summary>
	/// Runs the verb. Runs of different models, efforts or commits are shown in tables of their own; the counts are medians
	/// over all runs, failed ones included.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <param name="output">Receives the tables.</param>
	/// <param name="error">Receives what went wrong.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns 0 when the tables were written, and 1 when they were not.</returns>
	public static async Task<int> RunAsync(
		IReadOnlyList<string> arguments,
		TextWriter output,
		TextWriter error,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(error);

		List<AgentRun> runs;
		try
		{
			string file = new ArgumentReader(arguments, "--input").Required("--input");
			string[] lines = await File.ReadAllLinesAsync(file, cancellationToken).ConfigureAwait(false);
			runs =
			[
				.. lines.Where(static line => !string.IsNullOrWhiteSpace(line))
					.Select(static line => JsonSerializer.Deserialize(line, EvaluationJsonContext.Default.AgentRun)
						?? throw new JsonException("A line holds no run.")),
			];
			if (runs.Count == 0)
			{
				throw new ArgumentException($"'{file}' holds no run.");
			}
		}
		catch (Exception exception) when (exception is ArgumentException or IOException or JsonException)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			await error.WriteLineAsync(USAGE).ConfigureAwait(false);
			return BAD_ARGUMENTS;
		}

		foreach (var group in runs.GroupBy(static run => (run.Model, run.Effort, run.Commit)))
		{
			await output.WriteLineAsync($"model {group.Key.Model}, effort {group.Key.Effort}, commit {group.Key.Commit}")
				.ConfigureAwait(false);
			await output.WriteLineAsync(Row("task", "measure", AgentRun.WITHOUT, AgentRun.WITH)).ConfigureAwait(false);
			foreach (string task in AgentRun.Tasks)
			{
				List<AgentRun> without = [.. group.Where(run => run.Task == task && run.Mode == AgentRun.WITHOUT)];
				List<AgentRun> with = [.. group.Where(run => run.Task == task && run.Mode == AgentRun.WITH)];
				if (without.Count == 0 && with.Count == 0)
				{
					continue;
				}

				foreach ((string measure, Func<List<AgentRun>, string> value) in Measures())
				{
					await output.WriteLineAsync(Row(task, measure, value(without), value(with))).ConfigureAwait(false);
				}
			}

			await output.WriteLineAsync().ConfigureAwait(false);
		}

		return SUCCEEDED;
	}

	private static (string Name, Func<List<AgentRun>, string> Value)[] Measures() =>
	[
		("runs", static runs => runs.Count.ToString(CultureInfo.InvariantCulture)),
		("passed", static runs => runs.Count == 0 ? "-" : runs.Count(static run => run.Success).ToString(CultureInfo.InvariantCulture)),
		("iterations", static runs => Median(runs, static run => run.Iterations)),
		("input tokens", static runs => Median(runs, static run => run.InputTokens)),
		("output tokens", static runs => Median(runs, static run => run.OutputTokens)),
	];

	private static string Median(List<AgentRun> runs, Func<AgentRun, long> value)
	{
		if (runs.Count == 0)
		{
			return "-";
		}

		long[] sorted = [.. runs.Select(value).Order()];
		double median = (sorted[(sorted.Length - 1) / 2] + (double)sorted[sorted.Length / 2]) / 2;
		return median.ToString("0.#", CultureInfo.InvariantCulture);
	}

	private static string Row(string task, string measure, string without, string with) =>
		$"{task,-19}{measure,-15}{without,12}{with,12}";
}

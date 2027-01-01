// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Reports what a selection of test projects would have missed.
/// </summary>
internal static class CheckSelectionVerb
{
	/// <summary>
	/// The help text.
	/// </summary>
	public const string USAGE = """
		Usage:
		check-selection --truth <truth.json> --fault <id> [--selected <test project>]...
		""";

	private const int NOTHING_MISSED = 0;

	private const int BAD_ARGUMENTS = 1;

	private const int MISSED = 3;

	/// <summary>
	/// Runs the verb.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <param name="output">Receives the report as a JSON line.</param>
	/// <param name="error">Receives what went wrong.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns 0 when no failure lies outside the selection, 1 for bad arguments, and 3
	/// when one does.
	/// </returns>
	public static async Task<int> RunAsync(
		IReadOnlyList<string> arguments,
		TextWriter output,
		TextWriter error,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(error);

		try
		{
			ArgumentReader options = new(arguments, "--truth", "--fault", "--selected");
			string id = options.Required("--fault");
			string json = await File.ReadAllTextAsync(options.Required("--truth"), cancellationToken).ConfigureAwait(false);
			TruthSet? truth = JsonSerializer.Deserialize(json, EvaluationJsonContext.Default.TruthSet);
			RunResult result = truth?.Faults.FirstOrDefault(fault => fault.Id == id)?.Result
				?? throw new ArgumentException($"The truth set has no fault '{id}'.");
			HashSet<string> selected = [.. options.All("--selected").Select(static project => project.Replace('\\', '/'))];

			SelectionReport report = new()
			{
				Fault = id,
				MissedTests = [.. result.FailedTests.Where(test => !selected.Contains(test.Project))],
				MissedBrokenProjects = [.. result.BrokenProjects.Where(project => !selected.Contains(project))],
				UnknownProjects = [.. result.NotRunProjects.Where(project => !selected.Contains(project))],
			};
			await output.WriteLineAsync(JsonSerializer.Serialize(report, EvaluationJsonContext.Default.SelectionReport))
				.ConfigureAwait(false);
			return report.MissedTests.Count == 0 && report.MissedBrokenProjects.Count == 0 ? NOTHING_MISSED : MISSED;
		}
		catch (Exception exception) when (exception is ArgumentException or IOException or JsonException)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			await error.WriteLineAsync(USAGE).ConfigureAwait(false);
			return BAD_ARGUMENTS;
		}
	}
}

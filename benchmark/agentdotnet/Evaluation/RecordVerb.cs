// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Appends one agent run to a file of JSON lines.
/// </summary>
internal static class RecordVerb
{
	/// <summary>
	/// The help text.
	/// </summary>
	public const string USAGE = """
		Usage:
		record --output <runs.jsonl> --task <id> --mode <with|without> --model <id> --effort <level>
		--iterations <n> --input-tokens <n> --output-tokens <n> --success <true|false> --commit <hash>
		""";

	private const int SUCCEEDED = 0;

	private const int BAD_ARGUMENTS = 1;

	/// <summary>
	/// Runs the verb.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <param name="output">Receives the recorded line.</param>
	/// <param name="error">Receives what went wrong.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns 0 when the run was recorded, and 1 when it was not.</returns>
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
			ArgumentReader options = new(
				arguments,
				"--output", "--task", "--mode", "--model", "--effort", "--iterations", "--input-tokens", "--output-tokens",
				"--success", "--commit");
			string file = options.Required("--output");
			AgentRun run = new()
			{
				Task = OneOf(options, "--task", AgentRun.Tasks),
				Mode = OneOf(options, "--mode", [AgentRun.WITHOUT, AgentRun.WITH]),
				Model = NotBlank(options, "--model"),
				Effort = NotBlank(options, "--effort"),
				Iterations = checked((int)Count(options, "--iterations")),
				InputTokens = Count(options, "--input-tokens"),
				OutputTokens = Count(options, "--output-tokens"),
				Success = OneOf(options, "--success", ["true", "false"]) == "true",
				Commit = NotBlank(options, "--commit"),
			};

			string line = JsonSerializer.Serialize(run, EvaluationJsonContext.Default.AgentRun);
			await File.AppendAllTextAsync(file, line + "\n", cancellationToken).ConfigureAwait(false);
			await output.WriteLineAsync(line).ConfigureAwait(false);
			return SUCCEEDED;
		}
		catch (Exception exception) when (exception is ArgumentException or OverflowException or IOException)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			await error.WriteLineAsync(USAGE).ConfigureAwait(false);
			return BAD_ARGUMENTS;
		}
	}

	private static string NotBlank(ArgumentReader options, string name)
	{
		string value = options.Required(name);
		return string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"'{name}' is empty.") : value;
	}

	private static string OneOf(ArgumentReader options, string name, IReadOnlyList<string> allowed)
	{
		string value = options.Required(name);
		return allowed.Contains(value)
			? value
			: throw new ArgumentException($"'{name}' is one of {string.Join(", ", allowed)}.");
	}

	private static long Count(ArgumentReader options, string name) =>
		long.TryParse(options.Required(name), NumberStyles.None, CultureInfo.InvariantCulture, out long value)
			? value
			: throw new ArgumentException($"'{name}' is a whole number of zero or more.");
}

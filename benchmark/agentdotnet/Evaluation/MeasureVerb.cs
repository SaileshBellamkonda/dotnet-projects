// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Measures one run and writes it as a JSON line.
/// </summary>
internal static class MeasureVerb
{
	private const int SUCCEEDED = 0;

	private const int BAD_ARGUMENTS = 1;

	private const int NOT_MEASURED = 2;

	private const int COMMAND_FAILED = 3;

	/// <summary>
	/// Runs the verb.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <param name="runner">Runs the commands.</param>
	/// <param name="output">Receives the JSON line.</param>
	/// <param name="error">Receives what went wrong.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns 0 when the command succeeded, 1 for bad arguments, 2 when the preparation
	/// failed and nothing was measured, and 3 when the measured command failed.
	/// </returns>
	public static async Task<int> RunAsync(
		IReadOnlyList<string> arguments,
		ICommandRunner runner,
		TextWriter output,
		TextWriter error,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(error);

		MeasureOptions options;
		try
		{
			options = MeasureOptions.Parse(arguments);
		}
		catch (ArgumentException exception)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			await error.WriteLineAsync(MeasureOptions.USAGE).ConfigureAwait(false);
			return BAD_ARGUMENTS;
		}

		CommandResult commit = await runner.RunAsync(["git", "rev-parse", "HEAD"], options.Directory, cancellationToken)
			.ConfigureAwait(false);
		IReadOnlyList<string> command = GetMeasuredCommand(options);

		// A clean build and a command given as it is start from whatever state they find.
		if (options.Scenario is not (MeasureOptions.COMMAND or MeasureOptions.CLEAN_BUILD))
		{
			CommandResult preparation = await runner
				.RunAsync([.. options.Prefix, "dotnet", "build", options.Target!, "-c", options.Configuration!], options.Directory, cancellationToken)
				.ConfigureAwait(false);
			if (preparation.ExitCode != 0)
			{
				await error.WriteLineAsync($"The preparing build exited with code {preparation.ExitCode}; nothing was measured.")
					.ConfigureAwait(false);
				return NOT_MEASURED;
			}
		}

		CommandResult result = await RunMeasuredAsync(options, command, runner, cancellationToken).ConfigureAwait(false);
		Measurement measurement = new()
		{
			Scenario = options.Scenario,
			Command = command,
			Prefix = options.Prefix,
			ExitCode = result.ExitCode,
			Seconds = result.Elapsed.TotalSeconds,
			OutputBytes = result.OutputBytes,
			OutputLines = result.OutputLines,
			Machine = Environment.MachineName,
			OperatingSystem = RuntimeInformation.OSDescription,
			ProcessorCount = Environment.ProcessorCount,
			ProcessorCap = Environment.GetEnvironmentVariable("DOTNET_PROCESSOR_COUNT"),
			Commit = commit is { ExitCode: 0, FirstLine: { } hash } ? hash : "unknown",
			Configuration = options.Configuration,
		};

		string line = JsonSerializer.Serialize(measurement, EvaluationJsonContext.Default.Measurement);
		await output.WriteLineAsync(line).ConfigureAwait(false);
		if (options.Output is not null)
		{
			await File.AppendAllTextAsync(options.Output, line + "\n", cancellationToken).ConfigureAwait(false);
		}

		return result.ExitCode == 0 ? SUCCEEDED : COMMAND_FAILED;
	}

	private static IReadOnlyList<string> GetMeasuredCommand(MeasureOptions options) => options.Scenario switch
	{
		MeasureOptions.COMMAND => options.Command,
		MeasureOptions.CLEAN_BUILD => ["dotnet", "build", options.Target!, "-c", options.Configuration!, "--no-incremental"],
		MeasureOptions.TEST_PROJECT => ["dotnet", "test", "--project", options.Target!, "-c", options.Configuration!],
		_ => ["dotnet", "build", options.Target!, "-c", options.Configuration!],
	};

	private static async Task<CommandResult> RunMeasuredAsync(
		MeasureOptions options,
		IReadOnlyList<string> command,
		ICommandRunner runner,
		CancellationToken cancellationToken)
	{
		if (options.File is null)
		{
			return await runner.RunAsync([.. options.Prefix, .. command], options.Directory, cancellationToken).ConfigureAwait(false);
		}

		byte[] original = await File.ReadAllBytesAsync(options.File, cancellationToken).ConfigureAwait(false);
		try
		{
			await File.AppendAllTextAsync(options.File, "\r\n// Changed for a measurement.\r\n", cancellationToken).ConfigureAwait(false);
			return await runner.RunAsync([.. options.Prefix, .. command], options.Directory, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// Not cancellable: the source file must get its content back.
			await File.WriteAllBytesAsync(options.File, original, CancellationToken.None).ConfigureAwait(false);
		}
	}
}

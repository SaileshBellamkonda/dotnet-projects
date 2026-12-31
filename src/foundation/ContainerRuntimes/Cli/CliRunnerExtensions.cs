namespace GoldBull.ContainerRuntimes.Cli;

/// <summary>
/// Adds buffered execution to <see cref="ICliRunner" />.
/// </summary>
internal static class CliRunnerExtensions
{
	/// <summary>
	/// Runs a command and keeps what it writes.
	/// </summary>
	/// <param name="runner">The runner.</param>
	/// <param name="command">The command to run.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the exit code and the output.</returns>
	public static async Task<CliResult> CaptureAsync(this ICliRunner runner, CliCommand command, CancellationToken cancellationToken = default)
	{
		MemoryStream output = new();
		await using (output.ConfigureAwait(false))
		{
			MemoryStream error = new();
			await using (error.ConfigureAwait(false))
			{
				int exitCode = await runner.RunAsync(command, output, error, cancellationToken)
					.ConfigureAwait(false);

				return new CliResult(exitCode, output.ToArray(), error.ToArray());
			}
		}
	}
}

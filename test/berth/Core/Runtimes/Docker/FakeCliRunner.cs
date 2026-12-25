#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Tests.Runtimes.Docker;

/// <summary>
/// Records the commands and answers them with prepared results, in order.
/// </summary>
/// <param name="results">The results.</param>
internal sealed class FakeCliRunner(params CliResult[] results) : ICliRunner
{
	private readonly Queue<CliResult> _results = new(results);

	public List<CliCommand> Commands { get; } = [];

	/// <summary>
	/// Gets the content of each env file a command named, read while the command ran.
	/// </summary>
	public List<string> EnvironmentFiles { get; } = [];

	public static CliResult Success(string output) => new(0, Encoding.UTF8.GetBytes(output), default);

	public static CliResult Failure(string error) => new(1, default, Encoding.UTF8.GetBytes(error));

	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		Commands.Add(command);

		int file = command.Arguments.ToList().IndexOf("--env-file");

		if (file >= 0)
		{
			EnvironmentFiles.Add(await File.ReadAllTextAsync(command.Arguments[file + 1], cancellationToken)
				.ConfigureAwait(false));
		}

		CliResult result = _results.Count > 0 ? _results.Dequeue() : throw new InvalidOperationException("No result is prepared for this command.");

		await standardOutput.WriteAsync(result.Output, cancellationToken)
			.ConfigureAwait(false);

		await standardError.WriteAsync(result.Error, cancellationToken)
			.ConfigureAwait(false);

		return result.ExitCode;
	}
}

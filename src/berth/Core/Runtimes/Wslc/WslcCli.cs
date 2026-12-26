#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Starts the <c>wslc</c> command and reads how it ended.
/// </summary>
internal static partial class WslcCli
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	public const string Executable = "wslc";

	// Windows limits a command line to 32767 characters.
	private const int MaxBatchLength = 8000;

	/// <summary>
	/// Runs a command and fails when it does not succeed.
	/// </summary>
	/// <param name="runner">The runner that starts the command.</param>
	/// <param name="arguments">The arguments.</param>
	/// <param name="resource">The kind of resource the command works on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the result of the command.</returns>
	/// <exception cref="Models.DockerApiException">Thrown when the command fails.</exception>
	public static async Task<CliResult> RunAsync(ICliRunner runner, IReadOnlyList<string> arguments, CliResource resource, CancellationToken cancellationToken = default)
	{
		CliResult result = await runner.CaptureAsync(new CliCommand(Executable, arguments), cancellationToken)
			.ConfigureAwait(false);

		return result.EnsureSuccess(resource);
	}

	/// <summary>
	/// Lists resources and inspects the listed ones, in as many commands as the command line allows.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="list">The command that prints one identifier per line.</param>
	/// <param name="inspect">The command that takes the identifiers.</param>
	/// <param name="filters">The filters of the listing, or <see langword="null" />.</param>
	/// <param name="resource">The kind of resource.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the JSON arrays the inspections printed.</returns>
	/// <exception cref="Models.DockerApiException">Thrown when a command fails for another reason than a resource that is gone.</exception>
	public static async Task<IReadOnlyList<string>> InspectListedAsync(ICliRunner runner, IReadOnlyList<string> list, IReadOnlyList<string> inspect, FilterByProperty? filters, CliResource resource, CancellationToken cancellationToken = default)
	{
		List<string> arguments = [.. list];

		foreach ((string property, IDictionary<string, bool> values) in filters ?? [])
		{
			foreach (string value in values.Where(static value => value.Value).Select(static value => value.Key))
			{
				arguments.AddRange(["--filter", $"{property}={value}"]);
			}
		}

		CliResult listed = await RunAsync(runner, arguments, resource, cancellationToken)
			.ConfigureAwait(false);

		List<string> inspections = [];
		List<string> batch = [];
		int length = 0;

		foreach (string id in Lines(listed.OutputText).Distinct(StringComparer.Ordinal))
		{
			if (batch.Count > 0 && length + id.Length + 1 > MaxBatchLength)
			{
				await InspectBatchAsync().ConfigureAwait(false);
				batch.Clear();
				length = 0;
			}

			batch.Add(id);
			length += id.Length + 1;
		}

		if (batch.Count > 0)
		{
			await InspectBatchAsync().ConfigureAwait(false);
		}

		return inspections;

		async Task InspectBatchAsync()
		{
			CliResult inspected = await runner.CaptureAsync(new CliCommand(Executable, [.. inspect, .. batch]), cancellationToken)
				.ConfigureAwait(false);

			// A resource that was removed since the listing is left out; any other failure, also a silent one, counts.
			if (inspected.ExitCode != 0)
			{
				string[] errors = Lines(inspected.ErrorText);

				if (errors.Length == 0 || !errors.All(line => IsMissing(line, resource)))
				{
					throw CliError.ToException(resource, inspected);
				}
			}

			inspections.Add(inspected.OutputText);
		}
	}

	/// <summary>
	/// Gets the non-blank lines of a text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The trimmed lines.</returns>
	public static string[] Lines(string text)
		=> text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	/// <summary>
	/// Tells whether the error output says that <c>wslc</c> itself failed, rather than the process in the container.
	/// </summary>
	/// <param name="error">The error output.</param>
	/// <returns><see langword="true" /> if it holds the error code line of <c>wslc</c>.</returns>
	public static bool IsRefusal(string error) => ErrorCode().IsMatch(error);

	private static bool IsMissing(string line, CliResource resource)
		=> CliError.ToException(resource, new CliResult(1, default, Encoding.UTF8.GetBytes(line))).StatusCode == HttpStatusCode.NotFound;

	[GeneratedRegex(@"^Error code: (WSLC_E_|ERROR_|E_|WSA|0x)\w+\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
	private static partial Regex ErrorCode();
}

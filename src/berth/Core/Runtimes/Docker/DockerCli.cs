#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// What the operations of the <c>docker</c> command share.
/// </summary>
internal static class DockerCli
{
	/// <summary>
	/// The command.
	/// </summary>
	public const string Executable = "docker";

	// Windows limits a command line to 32767 characters, and a shell in between adds its own.
	private const int MaxBatchLength = 8000;

	/// <summary>
	/// Runs the command and throws if it fails.
	/// </summary>
	/// <param name="runner">The runner.</param>
	/// <param name="arguments">The arguments.</param>
	/// <param name="resource">The kind of resource the command addresses.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the result.</returns>
	public static async Task<CliResult> RunAsync(ICliRunner runner, IReadOnlyList<string> arguments, CliResource resource, CancellationToken cancellationToken)
	{
		CliResult result = await runner.CaptureAsync(new CliCommand(Executable, arguments), cancellationToken)
			.ConfigureAwait(false);

		return result.EnsureSuccess(resource);
	}

	/// <summary>
	/// Lists resources and inspects them, for the details a listing does not print reliably.
	/// </summary>
	/// <param name="runner">The runner.</param>
	/// <param name="list">The arguments of a listing that prints one ID per line.</param>
	/// <param name="inspect">The arguments that inspect the IDs appended to them.</param>
	/// <param name="filters">The filters of the listing.</param>
	/// <param name="resource">The kind of resource.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns one JSON object per resource.</returns>
	public static async Task<string[]> InspectListedAsync(ICliRunner runner, IReadOnlyList<string> list, IReadOnlyList<string> inspect, FilterByProperty? filters, CliResource resource, CancellationToken cancellationToken)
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

		string[] ids = [.. Lines(listed.OutputText).Distinct(StringComparer.Ordinal)];

		if (ids.Length == 0)
		{
			return [];
		}

		List<string> entries = [];

		foreach (string[] batch in Batches(ids))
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

			entries.AddRange(Lines(inspected.OutputText));
		}

		return [.. entries];
	}

	/// <summary>
	/// Splits output into its lines.
	/// </summary>
	/// <param name="text">The output.</param>
	/// <returns>The lines that hold something.</returns>
	public static string[] Lines(string text)
		=> text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	private static IEnumerable<string[]> Batches(string[] ids)
	{
		List<string> batch = [];
		int length = 0;

		foreach (string id in ids)
		{
			if (batch.Count > 0 && length + id.Length + 1 > MaxBatchLength)
			{
				yield return [.. batch];
				batch.Clear();
				length = 0;
			}

			batch.Add(id);
			length += id.Length + 1;
		}

		yield return [.. batch];
	}

	private static bool IsMissing(string line, CliResource resource)
		=> CliError.ToException(resource, new CliResult(1, default, Encoding.UTF8.GetBytes(line))).StatusCode == HttpStatusCode.NotFound;
}

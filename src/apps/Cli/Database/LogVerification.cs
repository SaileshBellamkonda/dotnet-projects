// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Evidence;

using Npgsql;

namespace GoldBull.Apps.Cli.Database;

/// <summary>The <c>verify-logs</c> command: compares the log entries with their signed checkpoints and prints what differs.</summary>
internal static class LogVerification
{
	/// <summary>Runs the command.</summary>
	/// <param name="connectionString">The connection string.</param>
	/// <param name="arguments">The arguments of the command line.</param>
	/// <param name="write">Writes one line of the result.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the exit code and, for a usage error, its reason.</returns>
	/// <exception cref="ArgumentException">Thrown when the connection string cannot be used.</exception>
	internal static async Task<(int ExitCode, string? Error)> RunAsync(
		string connectionString,
		DeployArguments arguments,
		Action<string> write,
		CancellationToken cancellationToken)
	{
		List<string> keys = [];
		IReadOnlyList<LogCheckpoint>? published = null;
		try
		{
			foreach (string path in arguments.PublicKeys)
			{
				keys.Add(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
			}

			if (arguments.Published is { } file)
			{
				if (!File.Exists(file))
				{
					return (ExitCodes.USAGE_ERROR, "the file of published checkpoints does not exist");
				}

				published = await new FileLogCheckpointPublisher(file).ReadAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
		{
			// The message of a file error names the path, which can be a connection string given by mistake.
			return (ExitCodes.USAGE_ERROR, $"a key file or the published file cannot be read ({exception.GetType().Name})");
		}

		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		await using (dataSource.ConfigureAwait(false))
		{
			LogVerificationReport report;
			try
			{
				report = await new LogCheckpointVerifier(dataSource).VerifyAsync(keys, published, cancellationToken).ConfigureAwait(false);
			}
			catch (ArgumentException exception) when (exception.ParamName is "pem" or "publicKeys")
			{
				return (ExitCodes.USAGE_ERROR, "a --public-key file is not an ECDSA P-384 public key in PEM form");
			}

			Print(report, write);

			return (report.IsAltered ? ExitCodes.LOGS_ALTERED : report.IsUnproven ? ExitCodes.LOGS_NOT_PROVEN : ExitCodes.SUCCESS, null);
		}
	}

	private static void Print(LogVerificationReport report, Action<string> write)
	{
		write(string.Create(CultureInfo.InvariantCulture, $"checkpoints: {report.Checkpoints}"));
		write("published copies compared: " + (report.PublishedCompared ? "yes" : "no"));
		foreach (LogVerificationFinding finding in report.Findings)
		{
			write(finding.Outcome.ToString()
				+ (finding.Sequence is { } sequence ? string.Create(CultureInfo.InvariantCulture, $" checkpoint={sequence}") : string.Empty)
				+ (finding.Partition is { } month ? " month=" + month : string.Empty));
			foreach (string export in finding.Exports)
			{
				write("  exported to " + export);
			}
		}

		write(report.IsAltered ? "altered" : report.IsUnproven ? "not proven" : "intact");
	}
}

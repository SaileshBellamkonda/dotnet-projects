// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.LogMgmt.Evidence;
using GoldBull.LogMgmt.Samples.Database;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Npgsql;

namespace GoldBull.LogMgmt.TamperEvidence;

/// <summary>What verification found before and after a row was altered.</summary>
internal sealed record TamperReport(LogVerificationReport Before, LogVerificationReport After);

/// <summary>Stores entries, has them sealed in signed checkpoints, verifies, alters one and verifies again.</summary>
internal static class TamperDemo
{
	private const string ORIGINAL = "Payment 7 of 100.00 approved";

	private static readonly Guid _application = Guid.Parse("11111111-2222-3333-4444-555555555555");

	public static async Task<TamperReport> RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
		string? given = configuration[SampleDatabase.ConnectionStringKey];
		// It alters a row and leaves checkpoints signed with a key that is thrown away: never on a database by surprise.
		if (!string.IsNullOrWhiteSpace(given) && !string.Equals(configuration["Sample:AllowTamper"], "true", StringComparison.OrdinalIgnoreCase))
		{
			throw new SampleStartupException(
				"This sample alters a stored entry and writes checkpoints that nobody can continue or remove. "
				+ "Add --Sample:AllowTamper=true only for a database that you will throw away.");
		}

		SampleDatabase database = await SampleDatabase.OpenAsync(given, [SampleSchema.Core, SampleSchema.Logging], cancellationToken)
			.ConfigureAwait(false);
		await using (database.ConfigureAwait(false))
		{
			// A host keeps the private key where the database cannot read it, and publishes where its owner cannot write.
			using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
			string publicKey = key.ExportSubjectPublicKeyInfoPem();
			DirectoryInfo published = Directory.CreateTempSubdirectory("goldbull-checkpoints-");
			try
			{
				FileLogCheckpointPublisher publisher = new(Path.Combine(published.FullName, "checkpoints.jsonl"));

				HostApplicationBuilder builder = Host.CreateApplicationBuilder();
				builder.Logging.SetMinimumLevel(LogLevel.Warning);
				builder.Services.AddNpgsqlDataSource(database.ConnectionString);
				builder.Services.AddLogManagementPostgreSqlInfrastructure();
				builder.Services.AddSingleton<ILogCheckpointSigner>(new EcdsaLogCheckpointSigner(key));
				builder.Services.AddSingleton<ILogCheckpointPublisher>(publisher);
				// The shortest window there is, so that the sample waits a minute and not a quarter of an hour.
				builder.Services.AddLogManagementPostgreSqlCheckpoints(configure: static options =>
				{
					options.WindowLength = TimeSpan.FromMinutes(1);
					options.GracePeriod = TimeSpan.FromSeconds(1);
					options.Interval = TimeSpan.FromSeconds(1);
				});
				using IHost host = builder.Build();

				await host.Services.GetRequiredService<ILogRepository>().WriteAsync(
					[Entry("Order 1001 placed"), Entry(ORIGINAL), Entry("Order 1001 shipped")], cancellationToken).ConfigureAwait(false);

				await host.StartAsync(cancellationToken).ConfigureAwait(false);
				await output.WriteLineAsync("Waiting for the window of the entries to close, about a minute.").ConfigureAwait(false);
				IReadOnlyList<LogCheckpoint> checkpoints = await WaitForSealAsync(publisher, cancellationToken).ConfigureAwait(false);
				await host.StopAsync(cancellationToken).ConfigureAwait(false);
				await output.WriteLineAsync($"Published {checkpoints.Count} signed checkpoints.").ConfigureAwait(false);

				NpgsqlDataSource dataSource = host.Services.GetRequiredService<NpgsqlDataSource>();
				LogCheckpointVerifier verifier = new(dataSource);
				LogVerificationReport before = await verifier.VerifyAsync([publicKey], checkpoints, cancellationToken).ConfigureAwait(false);
				await ShowAsync(output, "Before", before).ConfigureAwait(false);

				await AlterAsync(dataSource, cancellationToken).ConfigureAwait(false);
				await output.WriteLineAsync($"Someone who owns the database changes '{ORIGINAL}'.").ConfigureAwait(false);
				LogVerificationReport after = await verifier.VerifyAsync([publicKey], checkpoints, cancellationToken).ConfigureAwait(false);
				await ShowAsync(output, "After", after).ConfigureAwait(false);

				return new TamperReport(before, after);
			}
			finally
			{
				published.Delete(recursive: true);
			}
		}
	}

	private static LogEntry Entry(string message)
		=> new() { ApplicationId = _application, Timestamp = DateTimeOffset.UtcNow, Level = "Information", Message = message };

	private static async Task<IReadOnlyList<LogCheckpoint>> WaitForSealAsync(
		FileLogCheckpointPublisher publisher, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromMinutes(3));
		while (true)
		{
			IReadOnlyList<LogCheckpoint> checkpoints = await publisher.ReadAsync(limit.Token).ConfigureAwait(false);
			if (checkpoints.Sum(static checkpoint => checkpoint.Partitions.Sum(static partition => partition.Rows)) >= 3)
			{
				return checkpoints;
			}

			await Task.Delay(TimeSpan.FromSeconds(1), limit.Token).ConfigureAwait(false);
		}
	}

	// Stored entries refuse changes. The owner of the table can switch that refusal off, which is what checkpoints are for.
	private static async Task AlterAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(
			"ALTER TABLE logging.logs DISABLE TRIGGER tr_logs_reject_modification; "
			+ "UPDATE logging.logs SET message = 'Payment 7 of 1.00 approved' WHERE application_id = '11111111-2222-3333-4444-555555555555' AND message = 'Payment 7 of 100.00 approved'; "
			+ "ALTER TABLE logging.logs ENABLE TRIGGER tr_logs_reject_modification");
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task ShowAsync(TextWriter output, string title, LogVerificationReport report)
	{
		string verdict = report.IsAltered ? "ALTERED" : report.IsUnproven ? "unproven" : "intact";
		await output.WriteLineAsync($"{title} the change: {verdict}").ConfigureAwait(false);
		foreach (LogVerificationFinding finding in report.Findings)
		{
			await output.WriteLineAsync($"  {finding.Outcome} in checkpoint {finding.Sequence}, {finding.Partition}").ConfigureAwait(false);
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Retention;
using GoldBull.LogMgmt.Samples.Database;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Npgsql;

namespace GoldBull.LogMgmt.RetentionAndHolds;

/// <summary>What was stored after the run with the hold, and after the run that follows its release.</summary>
internal sealed record RetentionReport(IReadOnlyList<string> WhileHeld, IReadOnlyList<string> AfterRelease);

/// <summary>Stores entries in past months, places a legal hold, runs retention, releases the hold and runs it again.</summary>
internal static class RetentionDemo
{
	private const string RETENTION = "retention";

	private static readonly Guid _shop = Guid.Parse("11111111-2222-3333-4444-555555555555");
	private static readonly Guid _billing = Guid.Parse("22222222-2222-3333-4444-555555555555");

	public static async Task<RetentionReport> RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
		string? given = configuration[SampleDatabase.ConnectionStringKey];
		// Retention deletes for good, and this sample keeps one month: never on a database by surprise.
		if (!string.IsNullOrWhiteSpace(given) && !string.Equals(configuration["Sample:AllowDrop"], "true", StringComparison.OrdinalIgnoreCase))
		{
			throw new SampleStartupException(
				"This sample permanently drops every month older than the previous one from the database it is given. "
				+ "Add --Sample:AllowDrop=true only for a database whose entries you can lose.");
		}

		SampleDatabase database = await SampleDatabase.OpenAsync(given, [SampleSchema.Core, SampleSchema.Logging], cancellationToken)
			.ConfigureAwait(false);
		await using (database.ConfigureAwait(false))
		{
			ServiceCollection services = new();
			services.AddLogging();
			services.AddNpgsqlDataSource(database.ConnectionString);
			services.AddLogManagementPostgreSqlInfrastructure();
			services.AddLogManagementPostgreSqlRetention();
			ServiceProvider provider = services.BuildServiceProvider();
			await using (provider.ConfigureAwait(false))
			{
				NpgsqlDataSource dataSource = provider.GetRequiredService<NpgsqlDataSource>();
				ILogRetentionStore holds = provider.GetRequiredService<ILogRetentionStore>();

				// The database has partitions from the previous month on. A history needs older ones.
				NpgsqlCommand ensure = dataSource.CreateCommand("CALL logging.sp_ensure_partitions(4, 0)");
				await using (ensure.ConfigureAwait(false))
				{
					_ = await ensure.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}

				DateTimeOffset now = DateTimeOffset.UtcNow;
				DateTimeOffset thisMonth = new(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
				DateTimeOffset held = thisMonth.AddMonths(-3);
				DateTimeOffset expired = thisMonth.AddMonths(-2);
				await provider.GetRequiredService<ILogRepository>().WriteAsync(
					[
						Entry(_shop, held.AddDays(9), "Shop, three months ago"),
						Entry(_billing, held.AddDays(10), "Billing, three months ago"),
						Entry(_shop, expired.AddDays(9), "Shop, two months ago"),
						Entry(_shop, now, "Shop, this month"),
					],
					cancellationToken).ConfigureAwait(false);

				LogHoldPlacement placement = await holds.PlaceHoldAsync(
					_shop, held, held.AddMonths(1), "Dispute about an order", "sample", cancellationToken).ConfigureAwait(false);
				await output.WriteLineAsync($"Placed a hold on the shop application for {placement.Hold.From:yyyy-MM}.").ConfigureAwait(false);

				await RunRetentionAsync(database.ConnectionString, holds, expired, cancellationToken).ConfigureAwait(false);
				IReadOnlyList<string> whileHeld = await ShowAsync(dataSource, output, "With the hold", cancellationToken).ConfigureAwait(false);

				_ = await holds.ReleaseHoldAsync(placement.Hold.Id, "The dispute is settled", "sample", cancellationToken).ConfigureAwait(false);
				await output.WriteLineAsync("Released the hold.").ConfigureAwait(false);

				await RunRetentionAsync(database.ConnectionString, holds, held, cancellationToken).ConfigureAwait(false);
				IReadOnlyList<string> afterRelease = await ShowAsync(dataSource, output, "After the release", cancellationToken).ConfigureAwait(false);

				await output.WriteLineAsync("What retention recorded:").ConfigureAwait(false);
				foreach (LogPartitionHistoryEntry entry in await holds.ListHistoryAsync(cancellationToken).ConfigureAwait(false))
				{
					await output.WriteLineAsync($"  {entry.PartitionName} {entry.Action} by {entry.Actor}").ConfigureAwait(false);
				}

				return new RetentionReport(whileHeld, afterRelease);
			}
		}
	}

	private static LogEntry Entry(Guid application, DateTimeOffset time, string message)
		=> new() { ApplicationId = application, Timestamp = time, Level = "Information", Message = message };

	// The service runs once when its host starts. A real host leaves it running; this one stops it as soon as the month it
	// is waited for is gone. In production give it a login of its own, a member of goldbull_owner.
	private static async Task RunRetentionAsync(
		string connectionString, ILogRetentionStore store, DateTimeOffset goneMonth, CancellationToken cancellationToken)
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		builder.Services.AddNpgsqlDataSource(connectionString, serviceKey: RETENTION);
		builder.Services.AddLogManagementPostgreSqlRetentionService(RETENTION, static options =>
		{
			options.Enabled = true;
			options.KeepMonths = 1;
		});
		using IHost host = builder.Build();
		await host.StartAsync(cancellationToken).ConfigureAwait(false);

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromMinutes(1));
		while ((await store.ListPartitionsAsync(limit.Token).ConfigureAwait(false)).Any(partition => partition.From == goneMonth))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(200), limit.Token).ConfigureAwait(false);
		}

		await host.StopAsync(cancellationToken).ConfigureAwait(false);
	}

	private static async Task<IReadOnlyList<string>> ShowAsync(
		NpgsqlDataSource dataSource, TextWriter output, string title, CancellationToken cancellationToken)
	{
		List<string> messages = [];
		NpgsqlCommand command = dataSource.CreateCommand(
			"SELECT message FROM logging.logs WHERE application_id = ANY(@applications) ORDER BY timestamp");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("applications", new[] { _shop, _billing });
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					messages.Add(reader.GetString(0));
				}
			}
		}

		await output.WriteLineAsync($"{title}, these entries are stored:").ConfigureAwait(false);
		foreach (string message in messages)
		{
			await output.WriteLineAsync("  " + message).ConfigureAwait(false);
		}

		return messages;
	}
}

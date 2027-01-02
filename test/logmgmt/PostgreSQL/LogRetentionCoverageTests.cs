// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>
/// What retention records of a month before it drops it, and when it keeps one. At April 2020 with one kept month,
/// January and February are expired.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogRetentionCoverageTests(LogMgmtPostgreSqlContainerFixture fixture) : LogEvidenceTestBase(fixture)
{
	[Fact]
	public async Task Run_CoveredMonth_IsRecordedAsFullyCoveredAndRetiredAsync()
	{
		await InsertAsync("01", "2020-01-20+00");
		await SealAsync();

		LogRetentionRunResult result = await RetainAsync(required: true);

		Assert.Equal(["logs_2020_01", "logs_2020_02"], result.Dropped);
		LogCheckpoint record = (await ChainAsync())[1];
		Assert.Equal(LogCheckpointKind.Retirement, record.Kind);
		Assert.Equal((1L, 1L, 0), (record.Partitions[0].Rows, record.Partitions[0].CoveredRows, record.Partitions[0].DifferingWindows.Count));
		LogVerificationReport report = await VerifyAsync();
		Assert.All(report.Findings, static finding => Assert.Equal(LogVerificationOutcome.Retired, finding.Outcome));
		Assert.Equal((false, false), (report.IsAltered, report.IsUnproven));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Run_MonthWithUncoveredOrDifferingRows_IsKeptOnlyWithTheOptionAsync(bool required)
	{
		await InsertAsync("01", "2020-01-20+00", "altered");
		await SealAsync();
		await TamperAsync("UPDATE logging.logs SET message = 'x' WHERE message = 'altered'");
		await InsertAsync("02", "2020-04-15 12:00+00");

		LogRetentionRunResult result = await RetainAsync(required);

		Assert.Equal(required ? [] : ["logs_2020_01", "logs_2020_02"], result.Dropped);
		if (required)
		{
			Assert.Equal(["logs_2020_01", "logs_2020_02"], result.Held);
			Assert.Equal("1:Window", await ScalarAsync(CHAIN));
		}
		else
		{
			Assert.All((await VerifyAsync()).Findings, static finding => Assert.Equal(LogVerificationOutcome.RetiredWithoutFullCoverage, finding.Outcome));
		}
	}

	[Fact]
	public async Task Run_RowArrivingAfterTheCheck_KeepsAndAttachesTheMonthAsync()
	{
		await SealAsync();
		// A writer that commits while the detach waits for it.
		NpgsqlConnection writer = await Database.DataSource.OpenConnectionAsync(Token);
		await using (writer.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await writer.BeginTransactionAsync(Token);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand insert = new("INSERT INTO logging.logs (application_id, timestamp, level, message) VALUES ('11111111-2222-3333-4444-555555555555', '2020-01-15+00', 'Error', 'late')", writer, transaction);
				await using (insert.ConfigureAwait(true))
				{
					await insert.ExecuteNonQueryAsync(Token);
				}

				Task<LogRetentionRunResult> run = RetainAsync(required: true);
				while (await ScalarAsync("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE '%DETACH%' AND datname = current_database() AND pid <> pg_backend_pid()") is 0L)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
				}

				await transaction.CommitAsync(Token);
				LogRetentionRunResult result = await run.ConfigureAwait(true);

				Assert.Equal(["logs_2020_01"], result.Reattached);
			}
		}

		Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM logging.logs WHERE message = 'late'"));
	}

	[Fact]
	public async Task Run_StopBetweenDetachAndDrop_IsRecordedBeforeTheDropAsync()
	{
		await InsertAsync("01", "2020-01-20+00");
		await SealAsync();
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'DetachStarted', 'retention')");
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01 CONCURRENTLY");

		LogRetentionRunResult result = await RetainAsync(required: true);

		Assert.Contains("logs_2020_01", result.Dropped);
		Assert.All((await VerifyAsync()).Findings, static finding => Assert.Equal(LogVerificationOutcome.Retired, finding.Outcome));
	}

	[Fact]
	public void Host_RequiringCheckpointsWithoutTheRegistration_FailsToStart()
	{
		ServiceCollection services = new();
		services.AddLogging();
		services.AddKeyedSingleton("retention", Database.DataSource);
		services.AddLogManagementPostgreSqlRetentionService("retention", static options => options.RequireCheckpointBeforeDrop = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<InvalidOperationException>(() => provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList());
	}

	private async Task<LogRetentionRunResult> RetainAsync(bool required)
	{
		using LogRetentionService service = new(
			Database.DataSource,
			new LogRetentionOptions { Enabled = true, KeepMonths = 1, RequireCheckpointBeforeDrop = required, LockTimeout = TimeSpan.FromSeconds(20) },
			Clock,
			NullLogger<LogRetentionService>.Instance,
			new LogRetirementRecorder(Signer, Clock));

		return await service.RunOnceAsync(Token).ConfigureAwait(true);
	}
}

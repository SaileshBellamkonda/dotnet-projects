// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>What the checkpoint service seals, when, and when it refuses. At 12:07 the newest closed window ends at 11:45.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogCheckpointServiceTests(LogMgmtPostgreSqlContainerFixture fixture) : LogEvidenceTestBase(fixture)
{
	[Fact]
	public async Task Run_First_SealsEveryOlderRowMonthByMonthAsync()
	{
		await InsertAsync("01", "2020-01-20+00");
		await InsertAsync("01", "2020-04-15 11:44+00");
		await InsertAsync("02", "2020-02-20+00");
		// Too young.
		await InsertAsync("03", "2020-04-15 11:45+00");

		int sealedCount = await SealAsync();

		Assert.Equal(1, sealedCount);
		LogCheckpoint checkpoint = Assert.Single(await ChainAsync());
		Assert.Equal((1L, (DateTimeOffset?)null, new DateTimeOffset(2020, 4, 15, 11, 45, 0, TimeSpan.Zero)), (checkpoint.Sequence, checkpoint.From, checkpoint.To));
		Assert.Equal([("logs_2020_01", 2L), ("logs_2020_02", 1L)], checkpoint.Partitions.Select(static partition => (partition.Name, partition.Rows)));
	}

	[Fact]
	public async Task Run_AfterDowntime_SealsEveryWindowInOneChainAsync()
	{
		await SealAsync();
		await InsertAsync("03", "2020-04-15 12:10+00");
		Clock.Now = Clock.Now.AddHours(1);

		Assert.Equal(4, await SealAsync());
		Assert.Equal(0, await SealAsync());

		List<LogCheckpoint> chain = await ChainAsync();
		Assert.Equal([1L, 2, 3, 4, 5], chain.Select(static checkpoint => checkpoint.Sequence));
		Assert.All(chain.Skip(1).Zip(chain), static pair =>
		{
			Assert.Equal(pair.Second.To, pair.First.From);
			Assert.Equal(LogCheckpointCanonical.Hash(pair.Second), pair.First.PreviousHash);
		});
		Assert.Equal([0, 0, 1, 0, 0], chain.Select(static checkpoint => checkpoint.Partitions.Count));
	}

	[Fact]
	public async Task Run_TwoHostsAtOnce_KeepOneChainAsync()
	{
		await SealAsync();
		Clock.Now = Clock.Now.AddHours(2);

		int[] counts = await Task.WhenAll(SealAsync(), SealAsync());

		Assert.Equal(8, counts.Sum());
		Assert.Empty((await VerifyAsync()).Findings);
	}

	[Fact]
	public async Task Run_WithoutTheIndex_RefusesAndSaysHowToBuildItAsync()
	{
		await RunAsync("DROP INDEX logging.idx_logging_logs_created_at; CREATE INDEX idx_logging_logs_created_at ON ONLY logging.logs (created_at, id)");

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SealAsync());

		Assert.Contains("index-logs", exception.Message, StringComparison.Ordinal);
		Assert.Empty(await ChainAsync());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Run_WhenTheNewestPublishedCheckpointIsNotTheStoredOne_RefusesAsync(bool removed)
	{
		MemoryPublisher publisher = new();
		await SealAsync(publisher);
		if (removed)
		{
			await TamperAsync("DELETE FROM logging.checkpoints");
		}
		else
		{
			await TamperAsync("UPDATE logging.checkpoints SET range_to = range_to - interval '1 minute'");
		}

		Clock.Now = Clock.Now.AddHours(1);

		await Assert.ThrowsAsync<InvalidOperationException>(() => SealAsync(publisher));
		Assert.Equal(removed ? 0 : 1, (await ChainAsync()).Count);
	}

	[Fact]
	public async Task Run_APublishThatFailed_IsMadeUpLaterAsync()
	{
		MemoryPublisher publisher = new() { Fails = true };
		await SealAsync(publisher);
		Clock.Now = Clock.Now.AddMinutes(15);
		publisher.Fails = false;

		await SealAsync(publisher);

		Assert.Equal([1L, 2], publisher.Published.Select(static checkpoint => checkpoint.Sequence));
	}

	[Fact]
	public async Task Host_OnADatabaseWithoutTheScript_RefusesOnlyTheCheckpointsAsync()
	{
		await RunAsync("DELETE FROM core.schema_versions WHERE schema_name = 'logging' AND version = 5");
		using SchemaCheckHost writing = new(Database.DataSource, static services => services.AddLogManagementPostgreSqlInfrastructure());
		using SchemaCheckHost sealing = new(Database.DataSource, services =>
		{
			services.AddSingleton<ILogCheckpointSigner>(Signer);
			services.AddLogManagementPostgreSqlCheckpoints();
		});

		await writing.StartAsync(Token);
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => sealing.StartAsync(Token));

		Assert.Contains("checkpoint", exception.Message, StringComparison.Ordinal);
	}
}

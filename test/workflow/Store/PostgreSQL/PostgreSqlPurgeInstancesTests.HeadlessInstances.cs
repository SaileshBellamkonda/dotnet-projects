// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlPurgeInstancesTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHeadlessInstances_SkipsALockedInstanceWithoutWaiting()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// A date before every partition, so that a bounded call reads it.
		await InsertInstanceAtAsync("headless", _uncoveredBeforeFirst, ct).ConfigureAwait(true);

		NpgsqlConnection lockHolder = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (lockHolder.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await lockHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand lockRow = new("SELECT 1 FROM workflow.instances WHERE hub = @hub FOR UPDATE", lockHolder, transaction);
				await using (lockRow.ConfigureAwait(true))
				{
					_ = lockRow.Parameters.AddWithValue("hub", _store.HubName);
					_ = await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				int deleted = await DeleteHeadlessAsync(limit: null, full: false, ct).WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
				Assert.Equal(0, deleted);
				await transaction.RollbackAsync(ct).ConfigureAwait(true);
			}
		}

		Assert.True(await InstanceRowExistsAsync("headless", ct).ConfigureAwait(true));

		// Once the lock is released the same call takes the row: it was skipped because of the lock, not left alone.
		_ = await DeleteHeadlessAsync(limit: null, full: false, ct).ConfigureAwait(true);
		Assert.False(await InstanceRowExistsAsync("headless", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public Task DeleteHeadlessInstances_AnOrphanBeforeTheFirstPartition_GoesWhileAnOrphanOfACoveredMonthStays()
		=> AssertOnlyTheUncoveredOrphanGoesAsync(
			[("1990_01", "1990-01-01", "1990-02-01")],
			_uncoveredBeforeFirst,
			TestContext.Current.CancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public Task DeleteHeadlessInstances_AnOrphanBetweenTwoPartitions_GoesWhileAnOrphanOfACoveredMonthStays()
		=> AssertOnlyTheUncoveredOrphanGoesAsync(
			[("1990_01", "1990-01-01", "1990-02-01"), ("1990_03", "1990-03-01", "1990-04-01")],
			new DateTime(1990, 2, 15, 0, 0, 0, DateTimeKind.Utc),
			TestContext.Current.CancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public Task DeleteHeadlessInstances_AnOrphanAfterTheLastPartition_GoesWhileAnOrphanOfACoveredMonthStays()
		=> AssertOnlyTheUncoveredOrphanGoesAsync(
			[("1990_01", "1990-01-01", "1990-02-01")],
			new DateTime(2100, 6, 15, 0, 0, 0, DateTimeKind.Utc),
			TestContext.Current.CancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHeadlessInstances_AFullCall_GoesThroughOrphansOfCoveredMonthsToo()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await WithProbePartitionsAsync(
			[("1990_01", "1990-01-01", "1990-02-01")],
			async () =>
			{
				await InsertInstanceAtAsync("uncovered", _uncoveredBeforeFirst, ct).ConfigureAwait(true);
				await InsertInstanceAtAsync("covered", _coveredByFirstProbe, ct).ConfigureAwait(true);

				_ = await DeleteHeadlessAsync(limit: null, full: true, ct).ConfigureAwait(true);

				Assert.False(await InstanceRowExistsAsync("uncovered", ct).ConfigureAwait(true));
				Assert.False(await InstanceRowExistsAsync("covered", ct).ConfigureAwait(true));
			},
			ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHeadlessInstances_WithALimit_StopsAcrossTheUncoveredRanges()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await WithProbePartitionsAsync(
			[("1990_01", "1990-01-01", "1990-02-01")],
			async () =>
			{
				await InsertInstanceAtAsync("before", _uncoveredBeforeFirst, ct).ConfigureAwait(true);
				await InsertInstanceAtAsync("after", new DateTime(2100, 6, 15, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true);

				int deleted = await DeleteHeadlessAsync(limit: 1, full: false, ct).ConfigureAwait(true);

				Assert.Equal(1, deleted);
				bool beforeExists = await InstanceRowExistsAsync("before", ct).ConfigureAwait(true);
				bool afterExists = await InstanceRowExistsAsync("after", ct).ConfigureAwait(true);
				Assert.NotEqual(beforeExists, afterExists);
			},
			ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHeadlessInstances_AnOrphanInAPartitionWithAHandChosenName_IsLeftByABoundedCall()
	{
		// The partition's bound covers the month whatever the partition is called.
		CancellationToken ct = TestContext.Current.CancellationToken;
		await WithProbePartitionsAsync(
			[("handmade_backfill", "1990-05-01", "1990-06-01")],
			async () =>
			{
				await InsertInstanceAtAsync("covered", new DateTime(1990, 5, 15, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true);

				_ = await DeleteHeadlessAsync(limit: null, full: false, ct).ConfigureAwait(true);

				Assert.True(await InstanceRowExistsAsync("covered", ct).ConfigureAwait(true));
			},
			ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHeadlessInstances_AnOrphanOfAMonthDroppedAndCreatedAgain_IsLeftByABoundedCallAndDeletedByAFullOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await WithProbePartitionsAsync(
			[("1990_07", "1990-07-01", "1990-08-01")],
			async () =>
			{
				// The month is dropped by hand, its instance is left behind, and the month is created again.
				await ExecuteAsync("DROP TABLE workflow.executions_1990_07", ct).ConfigureAwait(true);
				await InsertInstanceAtAsync("orphan", new DateTime(1990, 7, 15, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true);
				await CreateProbePartitionAsync("1990_07", "1990-07-01", "1990-08-01", ct).ConfigureAwait(true);

				_ = await DeleteHeadlessAsync(limit: null, full: false, ct).ConfigureAwait(true);
				Assert.True(await InstanceRowExistsAsync("orphan", ct).ConfigureAwait(true));

				_ = await DeleteHeadlessAsync(limit: null, full: true, ct).ConfigureAwait(true);
				Assert.False(await InstanceRowExistsAsync("orphan", ct).ConfigureAwait(true));
			},
			ct).ConfigureAwait(true);
	}

	/// <summary>
	/// Seeds one orphan in <paramref name="uncovered"/>, which no partition covers, and one in the first probe month,
	/// then makes a bounded call: the first goes and the second stays.
	/// </summary>
	private async Task AssertOnlyTheUncoveredOrphanGoesAsync(
		(string Suffix, string From, string To)[] partitions,
		DateTime uncovered,
		CancellationToken cancellationToken)
		=> await WithProbePartitionsAsync(
			partitions,
			async () =>
			{
				await InsertInstanceAtAsync("uncovered", uncovered, cancellationToken).ConfigureAwait(true);
				await InsertInstanceAtAsync("covered", _coveredByFirstProbe, cancellationToken).ConfigureAwait(true);

				_ = await DeleteHeadlessAsync(limit: null, full: false, cancellationToken).ConfigureAwait(true);

				Assert.False(await InstanceRowExistsAsync("uncovered", cancellationToken).ConfigureAwait(true));
				Assert.True(await InstanceRowExistsAsync("covered", cancellationToken).ConfigureAwait(true));
			},
			cancellationToken).ConfigureAwait(true);

	/// <summary>Runs <paramref name="body"/> with throwaway <c>executions</c> partitions in place and drops them afterwards, as the database is shared.</summary>
	private async Task WithProbePartitionsAsync((string Suffix, string From, string To)[] partitions, Func<Task> body, CancellationToken cancellationToken)
	{
		try
		{
			foreach ((string suffix, string from, string to) in partitions)
			{
				await CreateProbePartitionAsync(suffix, from, to, cancellationToken).ConfigureAwait(true);
			}

			await body().ConfigureAwait(true);
		}
		finally
		{
			foreach ((string suffix, _, _) in partitions)
			{
				await ExecuteAsync($"DROP TABLE IF EXISTS workflow.executions_{suffix}", CancellationToken.None).ConfigureAwait(true);
			}
		}
	}

	/// <summary>Creates a throwaway <c>executions</c> partition, owned by the owner role as its parent is. A name that is no month name is allowed.</summary>
	private Task CreateProbePartitionAsync(string suffix, string from, string to, CancellationToken cancellationToken)
		=> ExecuteAsync(
			$"""
			CREATE TABLE workflow.executions_{suffix} PARTITION OF workflow.executions FOR VALUES FROM ('{from}+00') TO ('{to}+00');
			ALTER TABLE workflow.executions_{suffix} OWNER TO goldbull_owner;
			""",
			cancellationToken);

	/// <summary>Calls <c>workflow.sp_delete_headless_instances</c> and returns the number of instances it deleted.</summary>
	private async Task<int> DeleteHeadlessAsync(int? limit, bool full, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			full
				? "CALL workflow.sp_delete_headless_instances(@limit, 0, TRUE)"
				: "CALL workflow.sp_delete_headless_instances(@limit)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.Add(new NpgsqlParameter("limit", NpgsqlTypes.NpgsqlDbType.Integer) { Value = limit is null ? DBNull.Value : limit.Value });
			return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}
}
